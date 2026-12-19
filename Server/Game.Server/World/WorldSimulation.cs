// 维护服务端权威的玩家状态、输入缓存、30 Hz 逻辑步进、20 Hz 快照广播与周期指标日志。
using System;
using System.Collections.Generic;
using System.Diagnostics;
using Fantasy;
using Fantasy.Network;
using FPSGame.Shared;
using FPSGame.Shared.Simulation;

namespace FPSGame.Server.World
{
    // 游戏世界模拟器，只在 Game Scene 逻辑线程内被计时器与消息处理器调用。
    public sealed class WorldSimulation
    {
        // 逻辑 tick 的平均与最大耗时统计窗口。
        private const double MetricsIntervalSeconds = 5.0;

        // 在线玩家位置日志的输出间隔。
        private const double PositionIntervalSeconds = 2.0;

        // 新玩家初始血量。
        private const float InitialHealth = 100f;

        // 按键位中表示奔跑的最低标志位。
        private const uint RunButtonMask = 1u;

        // 开发期多客户端出生偏移列表，相对关卡出生点依次错开，避免玩家胶囊与相机重叠。
        private static readonly Vec3[] SpawnOffsets =
        {
            new Vec3(-1.2f, 0f, 0f),
            new Vec3(1.2f, 0f, 0f),
            new Vec3(-1.2f, 0f, 2.4f),
            new Vec3(1.2f, 0f, 2.4f)
        };

        // 判定出生位已被占用的最小水平距离，单位为米。
        private const float SpawnSeparation = 1.0f;

        // 共享碰撞世界，用于移动步进与台阶处理。
        private readonly CollisionWorld world;

        // 按玩家编号保存的权威状态。
        private readonly Dictionary<long, PlayerState> players = new Dictionary<long, PlayerState>();

        // 按玩家编号保存的已登录 Session，用于发送快照。
        private readonly Dictionary<long, Session> sessions = new Dictionary<long, Session>();

        // 每个玩家最新且尚未被逻辑 tick 消费的输入。
        private readonly Dictionary<long, PendingInput> pendingInputs = new Dictionary<long, PendingInput>();

        // 单调递增的服务端逻辑 tick。
        private uint serverTick;

        // 测量单次逻辑 tick 耗时。
        private readonly Stopwatch tickStopwatch = new Stopwatch();

        // 指标窗口内逻辑 tick 的累计耗时。
        private double logicTotalMilliseconds;

        // 指标窗口内单次逻辑 tick 的最大耗时。
        private double logicMaxMilliseconds;

        // 指标窗口内逻辑 tick 的采样次数。
        private int logicSamples;

        // 指标窗口内每帧快照的玩家项总数。
        private long snapshotPlayerTotal;

        // 指标窗口内每帧快照的估算字节总数。
        private long snapshotByteTotal;

        // 指标窗口内快照的采样次数。
        private int snapshotSamples;

        // 周期日志共用的单调时钟。
        private readonly Stopwatch logClock = Stopwatch.StartNew();

        // 上次输出指标日志的时间戳（秒）。
        private double lastMetricsSeconds;

        // 上次输出玩家位置日志的时间戳（秒）。
        private double lastPositionSeconds;

        // 使用共享碰撞世界创建模拟，出生点取自关卡数据。
        public WorldSimulation(CollisionWorld world)
        {
            this.world = world ?? throw new ArgumentNullException(nameof(world));
        }

        // 当前在线玩家数量。
        public int PlayerCount => players.Count;

        // 当前服务端逻辑 tick。
        public uint ServerTick => serverTick;

        // 登录后把玩家加入模拟，重复调用不重置已有状态。
        public void AddPlayer(long playerId, Session session)
        {
            if (playerId <= 0 || session == null)
            {
                return;
            }

            // 同一玩家重复登录时只刷新 Session 引用，保留位置、速度与输入序号。
            if (players.ContainsKey(playerId))
            {
                sessions[playerId] = session;
                return;
            }

            var state = new PlayerState
            {
                PlayerId = playerId,
                Position = SelectSpawnPosition(),
                Velocity = Vec3.Zero,
                Yaw = 0f,
                Pitch = 0f,
                Health = InitialHealth,
                AnimState = 0u,
                LastAckInput = 0u,
                Alive = true
            };
            players.Add(playerId, state);
            sessions.Add(playerId, session);
            Log.Info($"[World] spawn player={playerId} pos={state.Position}");
        }

        // 从出生偏移列表中选择第一个未被在线玩家占用的出生位置，避免多名玩家胶囊与相机重叠。
        private Vec3 SelectSpawnPosition()
        {
            for (var index = 0; index < SpawnOffsets.Length; index++)
            {
                var candidate = world.Spawn + SpawnOffsets[index];
                var occupied = false;
                foreach (var state in players.Values)
                {
                    var offset = state.Position - candidate;
                    if (offset.X * offset.X + offset.Z * offset.Z < SpawnSeparation * SpawnSeparation)
                    {
                        occupied = true;
                        break;
                    }
                }

                if (!occupied)
                {
                    return candidate;
                }
            }

            // 出生位全部占用时回退到关卡出生点。
            return world.Spawn;
        }

        // 从模拟中移除断线玩家，不存在时静默忽略。
        public void RemovePlayer(long playerId)
        {
            if (playerId <= 0)
            {
                return;
            }

            // 断线清理可能发生在场景销毁之后，三个表都要安全移除。
            if (players.Remove(playerId))
            {
                Log.Info($"[World] remove player={playerId}");
            }

            sessions.Remove(playerId);
            pendingInputs.Remove(playerId);
        }

        // 校验并缓存玩家最新输入，不直接修改玩家状态。
        public void QueueInput(long playerId, C2G_PlayerInput input)
        {
            // 只接受已登录并加入模拟的玩家输入。
            if (input == null || !players.TryGetValue(playerId, out var state))
            {
                return;
            }

            // 拒绝包含 NaN 或无穷大的输入，避免污染模拟状态。
            if (!float.IsFinite(input.MoveX) || !float.IsFinite(input.MoveZ) ||
                !float.IsFinite(input.Yaw) || !float.IsFinite(input.Pitch))
            {
                return;
            }

            // 只接受序号更大的输入，忽略重复、乱序以及已被应用过的旧输入。
            if (input.InputTick <= state.LastAckInput)
            {
                return;
            }

            if (pendingInputs.TryGetValue(playerId, out var previous) && input.InputTick <= previous.InputTick)
            {
                return;
            }

            // 移动分量长度超过 1 时归一化限幅。
            var moveX = input.MoveX;
            var moveZ = input.MoveZ;
            var lengthSquared = moveX * moveX + moveZ * moveZ;
            if (lengthSquared > 1f)
            {
                var scale = 1f / MathF.Sqrt(lengthSquared);
                moveX *= scale;
                moveZ *= scale;
            }

            pendingInputs[playerId] = new PendingInput
            {
                InputTick = input.InputTick,
                MoveX = moveX,
                MoveZ = moveZ,
                Yaw = input.Yaw,
                Pitch = input.Pitch,
                Buttons = input.Buttons
            };
        }

        // 按固定步长推进一帧权威移动，并输出周期指标与位置日志。
        public void TickLogic()
        {
            tickStopwatch.Restart();
            var dt = 1f / GameConstants.TickRate;

            // 每个玩家消费最新输入；没有新输入时仍以零移动方向步进。
            foreach (var state in players.Values)
            {
                var hasInput = pendingInputs.TryGetValue(state.PlayerId, out var input);
                if (hasInput)
                {
                    pendingInputs.Remove(state.PlayerId);
                }

                var wishDirection = Vec3.Zero;
                var run = false;
                if (hasInput)
                {
                    wishDirection = PlayerMotor.ComputeWishDirection(input.Yaw, input.MoveX, input.MoveZ);
                    run = (input.Buttons & RunButtonMask) != 0u;
                }

                PlayerMotor.Step(state.Position, state.Velocity, dt, wishDirection, run, world,
                    out var newPosition, out var newVelocity, out _);
                state.Position = newPosition;
                state.Velocity = newVelocity;

                // 只有应用了输入才更新视角与最后确认的输入序号。
                if (hasInput)
                {
                    state.Yaw = input.Yaw;
                    state.Pitch = input.Pitch;
                    state.LastAckInput = input.InputTick;
                }
            }

            serverTick++;
            tickStopwatch.Stop();
            var elapsed = tickStopwatch.Elapsed.TotalMilliseconds;
            logicTotalMilliseconds += elapsed;
            if (elapsed > logicMaxMilliseconds)
            {
                logicMaxMilliseconds = elapsed;
            }

            logicSamples++;

            // 周期日志：每 5 秒输出指标，每 2 秒输出在线玩家位置。
            var now = logClock.Elapsed.TotalSeconds;
            if (now - lastMetricsSeconds >= MetricsIntervalSeconds)
            {
                lastMetricsSeconds = now;
                var averageTick = logicSamples > 0 ? logicTotalMilliseconds / logicSamples : 0.0;
                var averagePlayers = snapshotSamples > 0 ? (double)snapshotPlayerTotal / snapshotSamples : 0.0;
                var averageBytes = snapshotSamples > 0 ? (double)snapshotByteTotal / snapshotSamples : 0.0;
                Log.Info($"[World] tick avg={averageTick:0.###}ms max={logicMaxMilliseconds:0.###}ms players={averagePlayers:0.#} snapBytes≈{averageBytes:0}");
                logicTotalMilliseconds = 0.0;
                logicMaxMilliseconds = 0.0;
                logicSamples = 0;
                snapshotPlayerTotal = 0;
                snapshotByteTotal = 0;
                snapshotSamples = 0;
            }

            if (now - lastPositionSeconds >= PositionIntervalSeconds)
            {
                lastPositionSeconds = now;
                foreach (var state in players.Values)
                {
                    Log.Info($"[World] player={state.PlayerId} pos={state.Position} yaw={state.Yaw:0.###} ack={state.LastAckInput}");
                }
            }
        }

        // 为每个已登录玩家构建并发送一帧快照，附带各自的 LastAckInput。
        public void TickSnapshot()
        {
            if (sessions.Count == 0)
            {
                return;
            }

            foreach (var pair in sessions)
            {
                if (!players.TryGetValue(pair.Key, out var receiver))
                {
                    continue;
                }

                var session = pair.Value;
                if (session.IsDisposed)
                {
                    continue;
                }

                // Create(false) 禁止发送后自动回收，由本方法手动 Dispose 归还对象池。
                var snapshot = G2C_Snapshot.Create(false);
                snapshot.ServerTick = serverTick;
                snapshot.LastAckInput = receiver.LastAckInput;

                // 只把存活玩家写入快照。
                foreach (var state in players.Values)
                {
                    if (!state.Alive)
                    {
                        continue;
                    }

                    var item = PlayerSnapshot.Create();
                    item.PlayerId = state.PlayerId;
                    item.X = state.Position.X;
                    item.Y = state.Position.Y;
                    item.Z = state.Position.Z;
                    item.Yaw = state.Yaw;
                    item.Health = state.Health;
                    item.AnimState = state.AnimState;
                    item.VX = state.Velocity.X;
                    item.VY = state.Velocity.Y;
                    item.VZ = state.Velocity.Z;
                    snapshot.Players.Add(item);
                }

                var playerCount = snapshot.Players.Count;
                var estimatedBytes = EstimateSnapshotBytes(snapshot);
                session.Send(snapshot);
                snapshot.Dispose();

                snapshotPlayerTotal += playerCount;
                snapshotByteTotal += estimatedBytes;
                snapshotSamples++;
            }
        }

        // 按 Protobuf 字段编码规则估算快照字节数，仅用于运行指标日志。
        private static int EstimateSnapshotBytes(G2C_Snapshot snapshot)
        {
            // 顶层两个 uint32 字段各占 1 字节标签加变长值。
            var size = 1 + VarintSize(snapshot.ServerTick) + 1 + VarintSize(snapshot.LastAckInput);
            var playersSize = 0;

            // 每个玩家项包含编号、八个浮点字段与动画状态。
            for (var index = 0; index < snapshot.Players.Count; index++)
            {
                var player = snapshot.Players[index];
                var playerSize = 1 + VarintSize((ulong)player.PlayerId);
                // X、Y、Z、Yaw、Health、VX、VY、VZ 各为 1 字节标签加 4 字节浮点值。
                playerSize += 8 * 5;
                playerSize += 1 + VarintSize(player.AnimState);
                playersSize += 1 + VarintSize((ulong)playerSize) + playerSize;
            }

            return size + 1 + VarintSize((ulong)playersSize) + playersSize;
        }

        // 计算无符号变长整数占用的字节数。
        private static int VarintSize(ulong value)
        {
            var size = 1;
            while (value >= 0x80UL)
            {
                value >>= 7;
                size++;
            }

            return size;
        }

        // 保存一条等待逻辑 tick 消费的输入。
        private struct PendingInput
        {
            // 输入序号。
            public uint InputTick;

            // 相机右方向移动分量，已限幅。
            public float MoveX;

            // 相机前方向移动分量，已限幅。
            public float MoveZ;

            // 水平视角弧度。
            public float Yaw;

            // 垂直视角弧度。
            public float Pitch;

            // 按键位，最低位表示奔跑。
            public uint Buttons;
        }
    }
}
