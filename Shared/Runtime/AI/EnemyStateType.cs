// 定义服务端与客户端共用的敌人状态编号，数值与快照 EnemySnapshot.State 一致。
namespace FPSGame.Shared.AI
{
    // 敌人 AI 状态，服务端写入快照，客户端据此驱动动画与表现。
    public enum EnemyStateType : uint
    {
        // 待机或在刷新点周围路径点巡逻。
        Idle = 0u,

        // 追击目标玩家。
        Chase = 1u,

        // 正在攻击目标玩家。
        Attack = 2u,

        // 已死亡，尸体保留在场景中等待移除。
        Dead = 3u
    }
}
