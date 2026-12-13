// 定义客户端与服务端共用的固定参数，禁止引用 Unity API。
namespace FPSGame.Shared
{
    /// <summary>
    /// 保存双端一致的游戏运行参数。
    /// </summary>
    public static class GameConstants
    {
        // 服务端逻辑帧率，每秒执行 30 次移动与战斗判定。
        public const int TickRate = 30;

        // 服务端快照发送频率，每秒向客户端发送 20 次状态。
        public const int SnapshotRate = 20;

        // 单局允许的最大玩家数量。
        public const int MaxPlayers = 16;

        // 玩家步行时的移动速度，单位为米每秒。
        public const float WalkSpeed = 3f;

        // 玩家奔跑时的移动速度，单位为米每秒。
        public const float RunSpeed = 5f;

        // 重力加速度，负值表示向下。
        public const float Gravity = -20f;

        // 贴地时施加的向下速度，用于保持地面检测稳定。
        public const float GroundStick = -2f;
    }
}
