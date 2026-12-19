// 处理客户端开火请求，校验登录身份后交给世界模拟裁决。
using System;
using Fantasy;
using Fantasy.Network;
using Fantasy.Tasks;
using FPSGame.Server.Combat;
using FPSGame.Server.Sessions;
using FPSGame.Server.World;

namespace FPSGame.Server.Handlers
{
    // 开火请求处理器，每个请求返回命中结果或错误码。
    [Message("Game")]
    public sealed class C2G_FireRequestHandler : MessageRPC<C2G_FireRequest, G2C_FireResponse>
    {
        // 校验 Session 已登录玩家身份，再把开火请求交给世界模拟处理。
        protected override async FTask Run(Session session, C2G_FireRequest request, G2C_FireResponse response, Action reply)
        {
            var player = session.GetComponent<SessionPlayer>();
            if (player == null || player.PlayerId <= 0)
            {
                response.ErrorCode = WeaponState.ErrorNotLoggedIn;
                Log.Warning($"[Combat] fire rejected session={session.PeerId} reason=not-logged-in");
                await FTask.CompletedTask;
                return;
            }

            // 世界模拟尚未创建或已销毁时按不可用拒绝。
            var simulation = GameSceneLifecycle.Simulation;
            if (simulation == null)
            {
                response.ErrorCode = WeaponState.ErrorNotLoggedIn;
                Log.Warning($"[Combat] fire rejected player={player.PlayerId} reason=simulation-unavailable");
                await FTask.CompletedTask;
                return;
            }

            simulation.HandleFire(player.PlayerId, request, response);
            await FTask.CompletedTask;
        }
    }
}
