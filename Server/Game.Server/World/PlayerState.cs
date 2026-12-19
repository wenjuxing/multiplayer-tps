// 保存单个玩家在服务端权威模拟中的状态。
using FPSGame.Shared.Simulation;

namespace FPSGame.Server.World
{
    // 服务端维护的玩家状态，供移动模拟、快照广播与后续战斗任务使用。
    public sealed class PlayerState
    {
        // 服务端分配的玩家编号。
        public long PlayerId;

        // 玩家胶囊中心的世界位置。
        public Vec3 Position;

        // 玩家当前的世界空间速度。
        public Vec3 Velocity;

        // 水平视角弧度，同时作为移动方向的基准。
        public float Yaw;

        // 垂直视角弧度。
        public float Pitch;

        // 当前血量。
        public float Health;

        // 动画状态编号。
        public uint AnimState;

        // 服务端最后应用的输入序号。
        public uint LastAckInput;

        // 玩家是否存活，死亡玩家不进入快照。
        public bool Alive;
    }
}
