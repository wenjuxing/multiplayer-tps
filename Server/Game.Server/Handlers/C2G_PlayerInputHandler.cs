// 处理客户端上报的移动与视角输入，只把已登录玩家的输入交给世界模拟缓存。
using Fantasy;
using Fantasy.Network;
using Fantasy.Tasks;
using FPSGame.Server.Sessions;
using FPSGame.Server.World;

namespace FPSGame.Server.Handlers
{
    // 单向输入消息处理器，不回复客户端，也不直接修改玩家位置。
    [Message("Game")]
    public sealed class C2G_PlayerInputHandler : Message<C2G_PlayerInput>
    {
        // 取 Session 上的玩家身份，已登录时把输入写入世界模拟的待消费缓存。
        protected override async FTask Run(Session session, C2G_PlayerInput message)
        {
            // 未登录连接没有 SessionPlayer，直接忽略输入。
            var player = session.GetComponent<SessionPlayer>();
            if (player != null && player.PlayerId > 0)
            {
                GameSceneLifecycle.Simulation?.QueueInput(player.PlayerId, message);
            }

            await FTask.CompletedTask;
        }
    }
}
