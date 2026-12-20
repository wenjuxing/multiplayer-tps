using System;
using System.Collections.Generic;
using Fantasy;

namespace FPSGame.Client
{
    // 保存快照中单个玩家的数据副本，脱离池化消息单独使用。
    public struct PlayerSnapshotData
    {
        // 玩家编号。
        public long PlayerId;

        // 玩家胶囊中心的世界坐标 X。
        public float X;

        // 玩家胶囊中心的世界坐标 Y。
        public float Y;

        // 玩家胶囊中心的世界坐标 Z。
        public float Z;

        // 水平朝向弧度。
        public float Yaw;

        // 当前血量。
        public float Health;

        // 动画状态编号。
        public uint AnimState;

        // 玩家是否存活。
        public bool Alive;

        // 世界速度 X。
        public float VX;

        // 世界速度 Y。
        public float VY;

        // 世界速度 Z。
        public float VZ;
    }

    // 保存快照中单个敌人的数据副本，脱离池化消息单独使用。
    public struct EnemySnapshotData
    {
        // 敌人编号。
        public long EnemyId;

        // 敌人胶囊中心的世界坐标 X。
        public float X;

        // 敌人胶囊中心的世界坐标 Y。
        public float Y;

        // 敌人胶囊中心的世界坐标 Z。
        public float Z;

        // 水平朝向弧度。
        public float Yaw;

        // 当前血量。
        public float Health;

        // 敌人状态：0 待机、1 追击、2 攻击、3 死亡。
        public uint State;
    }

    // 一帧快照的独立副本与本地接收时间。
    public sealed class SnapshotFrame
    {
        // 服务端逻辑 tick。
        public uint ServerTick;

        // 接收者最后被应用的输入序号。
        public uint LastAckInput;

        // 本地接收该快照的时间，供后续插值使用。
        public double ReceiveTime;

        // 当前帧包含的玩家列表。
        public PlayerSnapshotData[] Players;

        // 当前帧包含的敌人列表，包含尸体阶段。
        public EnemySnapshotData[] Enemies;
    }

    // 保存客户端收到的快照历史，供预测回滚与后续远端插值使用。
    public sealed class SnapshotBuffer
    {
        // 最多保留的快照帧数，约覆盖 1.6 秒的 20 Hz 快照。
        private const int Capacity = 32;

        // 按接收顺序保存的快照帧，最后一帧为最新。
        private readonly List<SnapshotFrame> frames = new List<SnapshotFrame>(Capacity);

        // 最新一帧快照，尚未收到时为 null。
        public SnapshotFrame Latest
        {
            get { return frames.Count > 0 ? frames[frames.Count - 1] : null; }
        }

        // 在回调内复制池化消息数据并记录接收时间，过期快照直接忽略。
        public bool Add(G2C_Snapshot message, double receiveTime)
        {
            if (message == null)
            {
                return false;
            }

            // 忽略 ServerTick 不大于最新帧的过期快照。
            var latest = Latest;
            if (latest != null && message.ServerTick <= latest.ServerTick)
            {
                return false;
            }

            var players = new PlayerSnapshotData[message.Players.Count];
            for (var index = 0; index < players.Length; index++)
            {
                var source = message.Players[index];
                players[index] = new PlayerSnapshotData
                {
                    PlayerId = source.PlayerId,
                    X = source.X,
                    Y = source.Y,
                    Z = source.Z,
                    Yaw = source.Yaw,
                    Health = source.Health,
                    AnimState = source.AnimState,
                    Alive = source.Alive,
                    VX = source.VX,
                    VY = source.VY,
                    VZ = source.VZ
                };
            }

            var enemies = new EnemySnapshotData[message.Enemies.Count];
            for (var index = 0; index < enemies.Length; index++)
            {
                var source = message.Enemies[index];
                enemies[index] = new EnemySnapshotData
                {
                    EnemyId = source.EnemyId,
                    X = source.X,
                    Y = source.Y,
                    Z = source.Z,
                    Yaw = source.Yaw,
                    Health = source.Health,
                    State = source.State
                };
            }

            var frame = new SnapshotFrame
            {
                ServerTick = message.ServerTick,
                LastAckInput = message.LastAckInput,
                ReceiveTime = receiveTime,
                Players = players,
                Enemies = enemies
            };
            frames.Add(frame);

            // 超出容量时丢弃最旧的一帧。
            if (frames.Count > Capacity)
            {
                frames.RemoveAt(0);
            }

            return true;
        }

        // 清空全部快照历史，断线或重新连接时调用。
        public void Clear()
        {
            frames.Clear();
        }

        // 按渲染时刻采样指定玩家：相邻两帧按本地接收时间插值，队列不足时停在最早一帧，不外推。
        public bool TrySamplePlayer(long playerId, double renderTime, out PlayerSnapshotData sample)
        {
            if (frames.Count == 0)
            {
                sample = default;
                return false;
            }

            // 渲染时刻不晚于最早一帧或队列只有一帧时，直接返回最早一帧中该玩家的数据，不做外推。
            var earliest = frames[0];
            if (frames.Count == 1 || renderTime <= earliest.ReceiveTime)
            {
                return TryFindPlayer(earliest, playerId, out sample);
            }

            // 渲染时刻不早于最新一帧时，返回最新一帧中该玩家的数据，不做外推。
            var latest = frames[frames.Count - 1];
            if (renderTime >= latest.ReceiveTime)
            {
                return TryFindPlayer(latest, playerId, out sample);
            }

            // 从队尾向前找到渲染时刻落入的相邻帧区间，older 不晚于渲染时刻，newer 晚于渲染时刻。
            var newerIndex = frames.Count - 1;
            while (newerIndex > 0 && frames[newerIndex - 1].ReceiveTime > renderTime)
            {
                newerIndex--;
            }

            var older = frames[newerIndex - 1];
            var newer = frames[newerIndex];
            var hasOlder = TryFindPlayer(older, playerId, out var olderPlayer);
            var hasNewer = TryFindPlayer(newer, playerId, out var newerPlayer);

            // 两帧都包含该玩家时按接收时间比例插值，离散字段取较新一帧。
            if (hasOlder && hasNewer)
            {
                // 存活状态变化（尤其是死亡到复活）时直接使用较新帧，避免从死亡点滑向出生点。
                if (olderPlayer.Alive != newerPlayer.Alive)
                {
                    sample = newerPlayer;
                    return true;
                }

                var duration = newer.ReceiveTime - older.ReceiveTime;
                var alpha = duration > 0.0 ? (float)((renderTime - older.ReceiveTime) / duration) : 1f;
                if (alpha < 0f)
                {
                    alpha = 0f;
                }
                else if (alpha > 1f)
                {
                    alpha = 1f;
                }

                // 水平朝向用最短角差值插值后再归一化到 -PI 到 PI。
                var yawDelta = ShortestAngleDelta(olderPlayer.Yaw, newerPlayer.Yaw);
                sample = new PlayerSnapshotData
                {
                    PlayerId = newerPlayer.PlayerId,
                    X = olderPlayer.X + (newerPlayer.X - olderPlayer.X) * alpha,
                    Y = olderPlayer.Y + (newerPlayer.Y - olderPlayer.Y) * alpha,
                    Z = olderPlayer.Z + (newerPlayer.Z - olderPlayer.Z) * alpha,
                    Yaw = NormalizeAngle(olderPlayer.Yaw + yawDelta * alpha),
                    Health = newerPlayer.Health,
                    AnimState = newerPlayer.AnimState,
                    Alive = newerPlayer.Alive,
                    VX = newerPlayer.VX,
                    VY = newerPlayer.VY,
                    VZ = newerPlayer.VZ
                };
                return true;
            }

            // 玩家只在较新帧出现时使用较新帧数据，属于快照真实位置而不是外推。
            if (hasNewer)
            {
                sample = newerPlayer;
                return true;
            }

            // 玩家只在较旧帧出现时冻结在较旧帧数据，等待视图超时移除。
            if (hasOlder)
            {
                sample = olderPlayer;
                return true;
            }

            sample = default;
            return false;
        }

        // 按渲染时刻采样指定敌人：相邻两帧按本地接收时间插值位置与朝向，状态变化或单帧出现时直接取对应帧。
        public bool TrySampleEnemy(long enemyId, double renderTime, out EnemySnapshotData sample)
        {
            if (frames.Count == 0)
            {
                sample = default;
                return false;
            }

            // 渲染时刻不晚于最早一帧或队列只有一帧时，直接返回最早一帧中该敌人的数据，不做外推。
            var earliest = frames[0];
            if (frames.Count == 1 || renderTime <= earliest.ReceiveTime)
            {
                return TryFindEnemy(earliest, enemyId, out sample);
            }

            // 渲染时刻不早于最新一帧时，返回最新一帧中该敌人的数据，不做外推。
            var latest = frames[frames.Count - 1];
            if (renderTime >= latest.ReceiveTime)
            {
                return TryFindEnemy(latest, enemyId, out sample);
            }

            // 从队尾向前找到渲染时刻落入的相邻帧区间，older 不晚于渲染时刻，newer 晚于渲染时刻。
            var newerIndex = frames.Count - 1;
            while (newerIndex > 0 && frames[newerIndex - 1].ReceiveTime > renderTime)
            {
                newerIndex--;
            }

            var older = frames[newerIndex - 1];
            var newer = frames[newerIndex];
            var hasOlder = TryFindEnemy(older, enemyId, out var olderEnemy);
            var hasNewer = TryFindEnemy(newer, enemyId, out var newerEnemy);

            // 两帧都包含该敌人时按接收时间比例插值，离散字段取较新一帧。
            if (hasOlder && hasNewer)
            {
                // 状态变化（尤其进入死亡）时直接使用较新帧，避免尸体跨状态插值。
                if (olderEnemy.State != newerEnemy.State)
                {
                    sample = newerEnemy;
                    return true;
                }

                var duration = newer.ReceiveTime - older.ReceiveTime;
                var alpha = duration > 0.0 ? (float)((renderTime - older.ReceiveTime) / duration) : 1f;
                if (alpha < 0f)
                {
                    alpha = 0f;
                }
                else if (alpha > 1f)
                {
                    alpha = 1f;
                }

                // 水平朝向用最短角差值插值后再归一化到 -PI 到 PI。
                var yawDelta = ShortestAngleDelta(olderEnemy.Yaw, newerEnemy.Yaw);
                sample = new EnemySnapshotData
                {
                    EnemyId = newerEnemy.EnemyId,
                    X = olderEnemy.X + (newerEnemy.X - olderEnemy.X) * alpha,
                    Y = olderEnemy.Y + (newerEnemy.Y - olderEnemy.Y) * alpha,
                    Z = olderEnemy.Z + (newerEnemy.Z - olderEnemy.Z) * alpha,
                    Yaw = NormalizeAngle(olderEnemy.Yaw + yawDelta * alpha),
                    Health = newerEnemy.Health,
                    State = newerEnemy.State
                };
                return true;
            }

            // 敌人只在较新帧出现时使用较新帧数据，属于快照真实位置而不是外推。
            if (hasNewer)
            {
                sample = newerEnemy;
                return true;
            }

            // 敌人只在较旧帧出现时使用较旧帧数据，等待视图在快照缺帧时移除。
            if (hasOlder)
            {
                sample = olderEnemy;
                return true;
            }

            sample = default;
            return false;
        }

        // 在一帧快照的敌人列表中查找指定敌人。
        public static bool TryFindEnemy(SnapshotFrame frame, long enemyId, out EnemySnapshotData enemy)
        {
            if (frame != null && frame.Enemies != null)
            {
                var enemies = frame.Enemies;
                for (var index = 0; index < enemies.Length; index++)
                {
                    if (enemies[index].EnemyId == enemyId)
                    {
                        enemy = enemies[index];
                        return true;
                    }
                }
            }

            enemy = default;
            return false;
        }

        // 计算从 from 转到 to 的最短角度差，结果位于 -PI 到 PI。
        private static float ShortestAngleDelta(float from, float to)
        {
            var delta = to - from;
            return delta - 2f * MathF.PI * MathF.Round(delta / (2f * MathF.PI));
        }

        // 把角度归一化到 -PI 到 PI，避免长时间累积后数值过大。
        private static float NormalizeAngle(float angle)
        {
            return angle - 2f * MathF.PI * MathF.Round(angle / (2f * MathF.PI));
        }

        // 在一帧快照中查找指定玩家的数据。
        public static bool TryFindPlayer(SnapshotFrame frame, long playerId, out PlayerSnapshotData player)
        {
            if (frame != null && frame.Players != null)
            {
                var players = frame.Players;
                for (var index = 0; index < players.Length; index++)
                {
                    if (players[index].PlayerId == playerId)
                    {
                        player = players[index];
                        return true;
                    }
                }
            }

            player = default;
            return false;
        }
    }
}
