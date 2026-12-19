// 处理客户端登录请求，通过账号服务校验账号密码并写入玩家会话身份。
using System;
using System.Threading;
using Fantasy;
using Fantasy.Network;
using Fantasy.Tasks;
using FPSGame.Server.Accounts;
using FPSGame.Server.Sessions;
using FPSGame.Server.World;
using FPSGame.Shared.Config;

namespace FPSGame.Server.Handlers
{
    // 登录请求处理器，账号校验失败按结果返回错误码，成功时创建玩家并返回编号与英雄编号。
    [Message("Game")]
    public sealed class C2G_LoginRequestHandler : MessageRPC<C2G_LoginRequest, G2C_LoginResponse>
    {
        // 校验账号密码，成功后写入 SessionPlayer、加入世界模拟并返回玩家编号与英雄编号。
        protected override async FTask Run(Session session, C2G_LoginRequest request, G2C_LoginResponse response, Action reply)
        {
            // 账号服务未配置或初始化失败时按服务不可用拒绝，不影响服务端其他功能。
            var accountService = GameSceneLifecycle.Accounts;
            LoginOutcome outcome;
            if (accountService == null)
            {
                outcome = new LoginOutcome(LoginResult.ServiceUnavailable);
            }
            else
            {
                outcome = await accountService.LoginAsync(request.Account, request.Password, CancellationToken.None);
            }

            // 登录失败时不创建 SessionPlayer、不分配 PlayerId，并按领域结果返回错误码。
            if (outcome.Result != LoginResult.Success)
            {
                response.ErrorCode = MapErrorCode(outcome.Result);
                Log.Warning($"[Login] rejected session={session.PeerId} reason={GetReason(outcome.Result)}");
                await FTask.CompletedTask;
                return;
            }

            // 登录成功后挂载或复用 SessionPlayer，同一连接重复登录保留原 PlayerId。
            var player = session.GetOrAddComponent<SessionPlayer>();

            // 连接正在关闭时无法挂组件，按服务不可用处理。
            if (player == null)
            {
                response.ErrorCode = MapErrorCode(LoginResult.ServiceUnavailable);
                Log.Warning($"[Login] rejected account={outcome.Account!.Username} session={session.PeerId} reason=session-closed");
                await FTask.CompletedTask;
                return;
            }

            if (player.PlayerId == 0)
            {
                player.PlayerId = SessionPlayer.AllocatePlayerId();
            }

            // 保存规范化账号，日志只记录账号与编号，不记录密码。
            player.Account = outcome.Account!.Username;
            SessionPlayer.Register(player);

            // 登录成功后使用共享英雄配置创建玩家状态，并把英雄编号返回给客户端。
            var hero = HeroConfig.Default;
            GameSceneLifecycle.Simulation?.AddPlayer(player.PlayerId, session, hero);
            response.PlayerId = player.PlayerId;
            response.HeroId = hero.HeroId;
            Log.Info($"[Login] account={player.Account} session={session.PeerId} player={player.PlayerId}");
            await FTask.CompletedTask;
        }

        // 把登录领域结果映射为响应错误码，数值沿用旧账号结果码。
        private static uint MapErrorCode(LoginResult result)
        {
            switch (result)
            {
                case LoginResult.InvalidInput:
                    return 1u;
                case LoginResult.InvalidCredentials:
                    return 2u;
                case LoginResult.Locked:
                    return 3u;
                default:
                    return 5u;
            }
        }

        // 返回日志使用的失败原因，不包含任何凭据。
        private static string GetReason(LoginResult result)
        {
            switch (result)
            {
                case LoginResult.InvalidInput:
                    return "invalid-input";
                case LoginResult.InvalidCredentials:
                    return "invalid-credentials";
                case LoginResult.Locked:
                    return "locked";
                default:
                    return "service-unavailable";
            }
        }
    }
}
