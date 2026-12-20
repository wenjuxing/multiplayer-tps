// 维护服务端权威的玩家与敌人状态、输入缓存、30 Hz 逻辑步进、20 Hz 快照广播与周期指标日志。
using System;
using System.Collections.Generic;
using System.Diagnostics;
using Fantasy;
using Fantasy.Network;
using FPSGame.Server.AI;
using FPSGame.Server.Combat;
using FPSGame.Shared;
using FPSGame.Shared.AI;
using FPSGame.Shared.Config;
using FPSGame.Shared.Level;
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

        // 玩家死亡后到复活的等待时间，单位为秒。
        private const double RespawnDelaySeconds = 3.0;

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

        // 每名玩家最多缓存的待消费输入数量，约 2 秒输入量，防止恶意客户端无限堆积。
        private const int MaxQueuedInputs = 64;

        // 共享碰撞世界，用于移动步进与台阶处理。
        private readonly CollisionWorld world;

        // 敌人刷新与 AI 更新器，在逻辑 tick 内更新并在快照中输出敌人状态。
        private readonly EnemySpawner enemySpawner;

        // 按玩家编号保存的权威状态。
        private readonly Dictionary<long, PlayerState> players = new Dictionary<long, PlayerState>();

        // 按玩家编号保存的已登录 Session，用于发送快照。
        private readonly Dictionary<long, Session> sessions = new Dictionary<long, Session>();

        // 按玩家编号保存的有序待消费输入队列，每个逻辑 tick 按顺序消费一条。
        private readonly Dictionary<long, Queue<PendingInput>> pendingInputs = new Dictionary<long, Queue<PendingInput>>();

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

        // 使用共享碰撞世界与关卡刷新点创建模拟，出生点与刷新点均取自关卡数据。
        public WorldSimulation(CollisionWorld world, IReadOnlyList<EnemySpawnData>? enemySpawnPoints = null)
        {
            this.world = world ?? throw new ArgumentNullException(nameof(world));
            enemySpawner = new EnemySpawner(this.world, enemySpawnPoints, BroadcastEnemyEvent, ApplyEnemyAttack);
        }

        // 当前在线玩家数量。
        public int PlayerCount => players.Count;

        // 当前服务端逻辑 tick。
        public uint ServerTick => serverTick;

        // 登录后把玩家加入模拟，重复调用不重置已有状态。
        public void AddPlayer(long playerId, Session session, HeroConfig hero)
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
                HeroId = hero.HeroId,
                Position = SelectSpawnPosition(),
                Velocity = Vec3.Zero,
                Yaw = 0f,
                Pitch = 0f,
                Health = hero.MaxHealth,
                AnimState = 0u,
                LastAckInput = 0u,
                Alive = true,
                RespawnAtSeconds = 0.0
            };
            players.Add(playerId, state);
            sessions.Add(playerId, session);
            Log.Info($"[World] spawn player={playerId} pos={state.Position}");
        }

        // 从出生偏移列表中选择第一个未被其他玩家占用的出生位置，excludePlayerId 用于复活时忽略自己。
        private Vec3 SelectSpawnPosition(long excludePlayerId = 0)
        {
            for (var index = 0; index < SpawnOffsets.Length; index++)
            {
                var candidate = world.Spawn + SpawnOffsets[index];
                var occupied = false;
                foreach (var state in players.Values)
                {
                    if (state.PlayerId == excludePlayerId)
                    {
                        continue;
                    }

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

        // 处理一次开火请求：校验存活、参数、射速与弹药，命中后结算伤害与死亡。
        public void HandleFire(long playerId, C2G_FireRequest request, G2C_FireResponse response)
        {
            if (!players.TryGetValue(playerId, out var shooter))
            {
                response.ErrorCode = WeaponState.ErrorNotLoggedIn;
                Log.Warning($"[Combat] fire rejected player={playerId} reason=unknown-player");
                return;
            }

            var now = logClock.Elapsed.TotalSeconds;

            // 死亡玩家不能开火，拒绝请求且不消耗弹药。
            if (!shooter.Alive)
            {
                response.ErrorCode = WeaponState.ErrorDead;
                Log.Info($"[Combat] fire rejected player={playerId} reason=dead");
                return;
            }

            // 拒绝包含 NaN、无穷大或零方向的射线参数，不消耗弹药。
            if (request == null ||
                !float.IsFinite(request.OriginX) || !float.IsFinite(request.OriginY) || !float.IsFinite(request.OriginZ) ||
                !float.IsFinite(request.DirX) || !float.IsFinite(request.DirY) || !float.IsFinite(request.DirZ))
            {
                response.ErrorCode = WeaponState.ErrorInvalidRequest;
                Log.Info($"[Combat] fire rejected player={playerId} reason=invalid");
                return;
            }

            // 方向由服务端归一化，零向量按非法请求拒绝。
            var direction = Vec3.Normalize(new Vec3(request.DirX, request.DirY, request.DirZ));
            if (direction.LengthSquared <= 0f)
            {
                response.ErrorCode = WeaponState.ErrorInvalidRequest;
                Log.Info($"[Combat] fire rejected player={playerId} reason=invalid-direction");
                return;
            }

            // 射速冷却或弹药校验失败时返回错误码且不扣弹药。
            if (!shooter.Weapon.TryConsume(now, out var errorCode))
            {
                response.ErrorCode = errorCode;
                var reason = errorCode == WeaponState.ErrorCooldown ? "cooldown" : "no-ammo";
                Log.Info($"[Combat] fire rejected player={playerId} reason={reason} ammo={shooter.Weapon.Ammo}");
                return;
            }

            // 用共享碰撞世界与玩家胶囊求最近命中，并填写响应。
            var origin = new Vec3(request.OriginX, request.OriginY, request.OriginZ);
            var hit = HitDetection.Cast(origin, direction, WeaponConfig.Default.Range, world, players.Values, enemySpawner.Enemies, playerId);
            response.Hit = hit.Hit;
            response.TargetId = hit.TargetId;
            response.HitX = hit.Point.X;
            response.HitY = hit.Point.Y;
            response.HitZ = hit.Point.Z;

            // 命中存活玩家时扣血，血量归零后置死亡并安排 3 秒后复活。
            if (hit.Hit == 1u && players.TryGetValue(hit.TargetId, out var target))
            {
                target.Health = MathF.Max(0f, target.Health - WeaponConfig.Default.Damage);
                if (target.Health <= 0f)
                {
                    target.Health = 0f;
                    target.Alive = false;
                    target.Velocity = Vec3.Zero;
                    target.RespawnAtSeconds = now + RespawnDelaySeconds;
                    pendingInputs.Remove(target.PlayerId);
                    Log.Info($"[Combat] fire player={playerId} accepted clientTick={request.ClientTick} ammo={shooter.Weapon.Ammo} " +
                             $"hit=player target={target.PlayerId} damage={WeaponConfig.Default.Damage:0.#} health={target.Health:0.#} killed=true");
                }
                else
                {
                    Log.Info($"[Combat] fire player={playerId} accepted clientTick={request.ClientTick} ammo={shooter.Weapon.Ammo} " +
                             $"hit=player target={target.PlayerId} damage={WeaponConfig.Default.Damage:0.#} health={target.Health:0.#} killed=false");
                }
            }
            else if (hit.Hit == 3u)
            {
                // 命中未死亡敌人时扣血并广播受击事件，血量归零后进入尸体阶段并广播死亡事件。
                if (enemySpawner.TryGetEnemy(hit.TargetId, out var enemy) && !enemy.IsDead)
                {
                    var damage = WeaponConfig.Default.Damage;
                    enemy.Health = MathF.Max(0f, enemy.Health - damage);
                    BroadcastEnemyEvent(enemy.EnemyId, EnemyEventType.Hit);
                    if (enemy.Health <= 0f)
                    {
                        enemy.Health = 0f;
                        enemy.State = EnemyStateType.Dead;
                        enemy.TargetPlayerId = 0;
                        enemy.CorpseRemoveAtSeconds = now + enemy.Config.CorpseLifetimeSeconds;
                        BroadcastEnemyEvent(enemy.EnemyId, EnemyEventType.Death);
                        Log.Info($"[Enemy] hit enemy={enemy.EnemyId} attacker={playerId} damage={damage:0.#} health={enemy.Health:0.#} killed=true");
                        Log.Info($"[Enemy] death enemy={enemy.EnemyId} killer={playerId} pos={enemy.Position}");
                        Log.Info($"[Combat] fire player={playerId} accepted clientTick={request.ClientTick} ammo={shooter.Weapon.Ammo} " +
                                 $"hit=enemy target={enemy.EnemyId} damage={damage:0.#} killed=true");
                    }
                    else
                    {
                        Log.Info($"[Enemy] hit enemy={enemy.EnemyId} attacker={playerId} damage={damage:0.#} health={enemy.Health:0.#} killed=false");
                        Log.Info($"[Combat] fire player={playerId} accepted clientTick={request.ClientTick} ammo={shooter.Weapon.Ammo} " +
                                 $"hit=enemy target={enemy.EnemyId} damage={damage:0.#} killed=false");
                    }
                }
                else
                {
                    Log.Info($"[Combat] fire player={playerId} accepted clientTick={request.ClientTick} ammo={shooter.Weapon.Ammo} " +
                             $"hit=enemy target={hit.TargetId} stale=true");
                }
            }
            else if (hit.Hit == 2u)
            {
                Log.Info($"[Combat] fire player={playerId} accepted clientTick={request.ClientTick} ammo={shooter.Weapon.Ammo} " +
                         $"hit=scene point={hit.Point} dist={hit.Distance:0.##}");
            }
            else
            {
                Log.Info($"[Combat] fire player={playerId} accepted clientTick={request.ClientTick} ammo={shooter.Weapon.Ammo} hit=none point={hit.Point}");
            }
        }

        // 向所有已登录且未释放的 Session 广播一条敌人事件，每个 Session 单独创建消息并在发送后归还对象池。
        private void BroadcastEnemyEvent(long enemyId, EnemyEventType eventType)
        {
            foreach (var session in sessions.Values)
            {
                if (session.IsDisposed)
                {
                    continue;
                }

                var message = G2C_EnemyEvent.Create();
                message.EnemyId = enemyId;
                message.EventType = (uint)eventType;
                session.Send(message);
                message.Dispose();
            }
        }

        // 结算敌人近战攻击：扣除玩家血量并记录攻击日志，血量归零时沿用 3 秒复活规则。
        private void ApplyEnemyAttack(EnemyState enemy, PlayerState target, double now)
        {
            var damage = enemy.Config.AttackDamage;
            target.Health = MathF.Max(0f, target.Health - damage);
            if (target.Health <= 0f)
            {
                target.Health = 0f;
                target.Alive = false;
                target.Velocity = Vec3.Zero;
                target.RespawnAtSeconds = now + RespawnDelaySeconds;
                pendingInputs.Remove(target.PlayerId);
                Log.Info($"[Enemy] attack enemy={enemy.EnemyId} player={target.PlayerId} damage={damage:0.#} health={target.Health:0.#} killed=true");
                Log.Info($"[Combat] enemy={enemy.EnemyId} killed player={target.PlayerId} respawnIn={RespawnDelaySeconds:0.#}");
            }
            else
            {
                Log.Info($"[Enemy] attack enemy={enemy.EnemyId} player={target.PlayerId} damage={damage:0.#} health={target.Health:0.#} killed=false");
            }
        }

        // 在出生位满血复活死亡玩家，并重置速度与武器状态。
        private void Respawn(PlayerState state)
        {
            // 按玩家英雄编号读取共享血量上限，配置缺失时记录错误且不再重复尝试。
            if (!HeroConfig.TryGet(state.HeroId, out var hero))
            {
                Log.Error($"[Combat] respawn failed player={state.PlayerId} reason=unknown-hero heroId={state.HeroId}");
                state.RespawnAtSeconds = double.PositiveInfinity;
                return;
            }

            state.Position = SelectSpawnPosition(state.PlayerId);
            state.Velocity = Vec3.Zero;
            state.Health = hero.MaxHealth;
            state.Alive = true;
            state.RespawnAtSeconds = 0.0;
            state.Weapon.Reset();
            // 复活后不继承死亡前的残留输入，后续只接受新生成的输入。
            pendingInputs.Remove(state.PlayerId);
            Log.Info($"[Combat] respawn player={state.PlayerId} pos={state.Position} health={state.Health:0.#}");
        }

        // 校验并按到达顺序缓存玩家输入，不直接修改玩家状态。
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

            // 死亡玩家不接收新输入，避免复活后消费死亡期间积压的过期指令。
            if (!state.Alive)
            {
                return;
            }

            // 只接受序号更大的输入，忽略重复、乱序以及已被应用过的旧输入。
            if (input.InputTick <= state.LastAckInput || input.InputTick <= state.LastQueuedInput)
            {
                return;
            }

            if (!pendingInputs.TryGetValue(playerId, out var queue))
            {
                queue = new Queue<PendingInput>();
                pendingInputs.Add(playerId, queue);
            }

            // 队列已满时忽略新输入，等待后续逻辑 tick 消费后恢复接收。
            if (queue.Count >= MaxQueuedInputs)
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

            queue.Enqueue(new PendingInput
            {
                InputTick = input.InputTick,
                MoveX = moveX,
                MoveZ = moveZ,
                Yaw = input.Yaw,
                Pitch = input.Pitch,
                Buttons = input.Buttons
            });
            state.LastQueuedInput = input.InputTick;
        }

        // 按固定步长推进一帧权威移动，并输出周期指标与位置日志。
        public void TickLogic()
        {
            tickStopwatch.Restart();
            var dt = 1f / GameConstants.TickRate;
            var now = logClock.Elapsed.TotalSeconds;

            // 每个玩家按发送顺序消费一条输入；死亡玩家跳过移动并在倒计时结束后复活。
            foreach (var state in players.Values)
            {
                if (!state.Alive)
                {
                    pendingInputs.Remove(state.PlayerId);
                    if (now >= state.RespawnAtSeconds)
                    {
                        Respawn(state);
                    }

                    continue;
                }

                // 队列为空时保持现有状态，不额外推进物理，确保客户端按输入序号重放可复现服务端结果。
                if (!pendingInputs.TryGetValue(state.PlayerId, out var queue) || queue.Count == 0)
                {
                    continue;
                }

                var input = queue.Dequeue();
                if (queue.Count == 0)
                {
                    pendingInputs.Remove(state.PlayerId);
                }

                var wishDirection = PlayerMotor.ComputeWishDirection(input.Yaw, input.MoveX, input.MoveZ);
                var run = (input.Buttons & RunButtonMask) != 0u;
                PlayerMotor.Step(state.Position, state.Velocity, dt, wishDirection, run, world,
                    out var newPosition, out var newVelocity, out _);
                state.Position = newPosition;
                state.Velocity = newVelocity;
                state.Yaw = input.Yaw;
                state.Pitch = input.Pitch;
                state.LastAckInput = input.InputTick;
            }

            // 在玩家移动之后更新敌人，使追击与攻击使用本 tick 最新的玩家位置。
            enemySpawner.Tick(dt, now, players);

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

                // 所有在线玩家写入快照，死亡玩家通过 Alive 字段标记。
                foreach (var state in players.Values)
                {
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
                    item.Alive = state.Alive;
                    snapshot.Players.Add(item);
                }

                // 所有当前敌人写入快照，死亡尸体在保留时间内同样输出并标记 State=3。
                var enemyList = enemySpawner.Enemies;
                for (var index = 0; index < enemyList.Count; index++)
                {
                    var enemy = enemyList[index];
                    var item = EnemySnapshot.Create();
                    item.EnemyId = enemy.EnemyId;
                    item.X = enemy.Position.X;
                    item.Y = enemy.Position.Y;
                    item.Z = enemy.Position.Z;
                    item.Yaw = enemy.Yaw;
                    item.Health = enemy.Health;
                    item.State = (uint)enemy.State;
                    snapshot.Enemies.Add(item);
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

            // 每个玩家项包含编号、八个浮点字段、动画状态与存活标记。
            for (var index = 0; index < snapshot.Players.Count; index++)
            {
                var player = snapshot.Players[index];
                var playerSize = 1 + VarintSize((ulong)player.PlayerId);
                // X、Y、Z、Yaw、Health、VX、VY、VZ 各为 1 字节标签加 4 字节浮点值。
                playerSize += 8 * 5;
                playerSize += 1 + VarintSize(player.AnimState);
                // Alive 布尔字段为 1 字节标签加 1 字节值。
                playerSize += 2;
                playersSize += 1 + VarintSize((ulong)playerSize) + playerSize;
            }

            // 每个敌人项包含编号、五个浮点字段与状态字段。
            var enemiesSize = 0;
            for (var index = 0; index < snapshot.Enemies.Count; index++)
            {
                var enemy = snapshot.Enemies[index];
                var enemySize = 1 + VarintSize((ulong)enemy.EnemyId);
                // X、Y、Z、Yaw、Health 各为 1 字节标签加 4 字节浮点值。
                enemySize += 5 * 5;
                enemySize += 1 + VarintSize(enemy.State);
                enemiesSize += 1 + VarintSize((ulong)enemySize) + enemySize;
            }

            return size + 1 + VarintSize((ulong)playersSize) + playersSize +
                   1 + VarintSize((ulong)enemiesSize) + enemiesSize;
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
