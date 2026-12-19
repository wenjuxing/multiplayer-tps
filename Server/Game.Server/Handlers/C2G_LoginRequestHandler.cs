using System;
using Fantasy;
using Fantasy.Network;
using Fantasy.Tasks;
using FPSGame.Server.Sessions;
using FPSGame.Server.World;
using FPSGame.Shared.Config;

namespace FPSGame.Server.Handlers
{
    // 处理开发期登录请求，分配玩家编号并保存到 Session 组件
    [Message("Game")]
    public sealed class C2G_LoginRequestHandler : MessageRPC<C2G_LoginRequest, G2C_LoginResponse>
    {
        // 校验账号密码非空，写入 SessionPlayer 并返回玩家编号
        protected override async FTask Run(Session session, C2G_LoginRequest request, G2C_LoginResponse response, Action reply)
        {
            // 开发期只要求账号密码非空，真实校验在 T13 替换
            if (string.IsNullOrWhiteSpace(request.Account) || string.IsNullOrWhiteSpace(request.Password))
            {
                response.ErrorCode = 1001;
                Log.Warning($"[Login] rejected session={session.PeerId} reason=empty");
                await FTask.CompletedTask;
                return;
            }

            var player = session.GetOrAddComponent<SessionPlayer>();

            // 连接正在关闭时无法挂组件，按登录失败处理
            if (player == null)
            {
                response.ErrorCode = 1001;
                Log.Warning($"[Login] rejected account={request.Account} session={session.PeerId} reason=session-closed");
                await FTask.CompletedTask;
                return;
            }

            // 同一连接重复登录时复用已有的玩家编号
            if (player.PlayerId == 0)
            {
                player.PlayerId = SessionPlayer.AllocatePlayerId();
            }

            player.Account = request.Account;
            SessionPlayer.Register(player);

            // 登录成功后使用共享英雄配置创建玩家状态，并把英雄编号返回给客户端
            var hero = HeroConfig.Default;
            GameSceneLifecycle.Simulation?.AddPlayer(player.PlayerId, session, hero);
            response.PlayerId = player.PlayerId;
            response.HeroId = hero.HeroId;

            // 日志只记录账号与编号，不记录密码
            Log.Info($"[Login] account={request.Account} session={session.PeerId} player={player.PlayerId}");
            await FTask.CompletedTask;
        }
    }
}
