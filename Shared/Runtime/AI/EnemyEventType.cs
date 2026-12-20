// 定义服务端与客户端共用的敌人事件编号，数值与 G2C_EnemyEvent.EventType 一致。
namespace FPSGame.Shared.AI
{
    // 敌人表现事件类型，由服务端广播给已登录客户端驱动特效与动画。
    public enum EnemyEventType : uint
    {
        // 敌人受到玩家射击伤害。
        Hit = 1u,

        // 敌人死亡。
        Death = 2u,

        // 敌人发动一次近战攻击。
        Attack = 3u
    }
}
