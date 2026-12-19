using System.Collections.Generic;
using System.Threading;
using Fantasy;
using Fantasy.Entitas;
using Fantasy.Network;
using FPSGame.Server.World;

namespace FPSGame.Server.Sessions
{
    // 保存单个连接的登录身份，并在断线时清理在线玩家表
    public sealed class SessionPlayer : Entity
    {
        // 在线玩家表，v1 只有一个 Game Scene，暂时用静态表保存
        private static readonly Dictionary<long, SessionPlayer> onlinePlayers = new();

        // 开发期玩家编号计数器，从 1 开始
        private static long nextPlayerId;

        // 服务端分配的玩家编号
        public long PlayerId;

        // 登录账号，开发期不保存密码
        public string Account = string.Empty;

        // 分配一个新的开发期玩家编号
        public static long AllocatePlayerId()
        {
            return Interlocked.Increment(ref nextPlayerId);
        }

        // 把已登录玩家加入在线玩家表
        public static void Register(SessionPlayer player)
        {
            if (player.PlayerId > 0)
            {
                onlinePlayers[player.PlayerId] = player;
            }
        }

        // 从在线玩家表移除已断线玩家
        public static void Unregister(SessionPlayer player)
        {
            if (player.PlayerId > 0)
            {
                onlinePlayers.Remove(player.PlayerId);
            }
        }

        // 按玩家编号查找在线玩家
        public static bool TryGet(long playerId, out SessionPlayer? player)
        {
            return onlinePlayers.TryGetValue(playerId, out player);
        }
    }

    // Session 断开时清理玩家身份并打印离线日志
    [Entity("Game")]
    public sealed class SessionPlayerDestroySystem : DestroySystem<SessionPlayer>
    {
        // 移除在线记录、打印离线日志并清空池化字段
        protected override void Destroy(SessionPlayer self)
        {
            var session = self.GetHost<Session>();
            SessionPlayer.Unregister(self);
            // 断线时把玩家从世界模拟移除，后续快照不再包含该玩家
            GameSceneLifecycle.Simulation?.RemovePlayer(self.PlayerId);
            Log.Info($"[Login] offline player={self.PlayerId} account={self.Account} session={session?.PeerId}");
            self.PlayerId = 0;
            self.Account = string.Empty;
        }
    }
}
