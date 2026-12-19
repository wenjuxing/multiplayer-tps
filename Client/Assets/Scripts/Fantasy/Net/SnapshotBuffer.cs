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

        // 世界速度 X。
        public float VX;

        // 世界速度 Y。
        public float VY;

        // 世界速度 Z。
        public float VZ;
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
                    VX = source.VX,
                    VY = source.VY,
                    VZ = source.VZ
                };
            }

            var frame = new SnapshotFrame
            {
                ServerTick = message.ServerTick,
                LastAckInput = message.LastAckInput,
                ReceiveTime = receiveTime,
                Players = players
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
