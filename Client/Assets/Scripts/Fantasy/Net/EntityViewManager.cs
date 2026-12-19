// 按快照差集管理远端玩家角色视图的创建、插值更新、存活显隐与超时销毁。
using System.Collections.Generic;
using FPSGame.Shared.Config;
using FPSGame.Shared.Simulation;

namespace FPSGame.Client
{
    // 远端玩家视图管理器，复用会话级角色资源创建和销毁角色外观。
    public sealed class EntityViewManager
    {
        // 远端玩家连续未出现在快照中的超时时间，单位为秒。
        private const float RemoteTimeoutSeconds = 2.0f;

        // 会话级角色资源加载器，创建视图时复用其目录、武器与动画资源。
        private readonly HeroAssetLoader heroAssets;

        // 按玩家编号保存的远端视图。
        private readonly Dictionary<long, RemotePlayerView> views = new Dictionary<long, RemotePlayerView>();

        // 当前远端视图数量。
        public int ViewCount => views.Count;

        // 使用会话级角色资源创建远端视图管理器。
        public EntityViewManager(HeroAssetLoader heroAssets)
        {
            this.heroAssets = heroAssets;
        }

        // 根据最新快照的玩家列表创建新视图、刷新出现时间，并销毁超时的视图。
        public void Apply(SnapshotFrame frame, long localPlayerId)
        {
            if (frame == null || frame.Players == null)
            {
                return;
            }

            // 以快照本地接收时间作为出现时间基准，不依赖服务端时钟。
            var now = frame.ReceiveTime;
            var players = frame.Players;
            for (var index = 0; index < players.Length; index++)
            {
                var player = players[index];

                // 本地玩家由预测驱动，不创建远端视图。
                if (player.PlayerId == localPlayerId)
                {
                    continue;
                }

                if (views.TryGetValue(player.PlayerId, out var existing))
                {
                    // 已存在视图只刷新最近出现时间，不重建物体。
                    existing.LastSeenTime = now;
                    continue;
                }

                // 快照暂不包含 HeroId，v1 所有远端玩家统一使用默认 1001 角色。
                var view = new RemotePlayerView(player.PlayerId, heroAssets, HeroConfig.Default,
                    player.X, player.Y, player.Z, player.Yaw);
                view.LastSeenTime = now;
                views.Add(player.PlayerId, view);
            }

            // 连续超过超时时间未出现的视图销毁并移出视图表。
            RemoveExpiredViews(now);
        }

        // 按渲染时刻用快照插值更新所有远端角色的位置、朝向、存活与移动动画。
        public void UpdateViews(SnapshotBuffer buffer, double renderTime, float deltaTime)
        {
            if (buffer == null)
            {
                return;
            }

            foreach (var view in views.Values)
            {
                // 采样成功才更新位置与状态，失败时保持最后一次有效位置，不做预测或外推。
                if (buffer.TrySamplePlayer(view.PlayerId, renderTime, out var sample))
                {
                    view.SetTransform(sample.X, sample.Y, sample.Z, sample.Yaw);
                    view.SetAlive(sample.Alive);
                    view.SetLocomotion(new Vec3(sample.VX, sample.VY, sample.VZ), sample.Yaw);
                }

                view.Tick(deltaTime);
            }
        }

        // 销毁全部远端角色视图并清空视图表，断线或停止运行时调用。
        public void Clear()
        {
            foreach (var view in views.Values)
            {
                view.Dispose();
            }

            views.Clear();
        }

        // 销毁连续超时未出现的远端视图，先收集编号再移除以避免遍历中修改字典。
        private void RemoveExpiredViews(double now)
        {
            List<long> expiredIds = null;
            foreach (var pair in views)
            {
                if (now - pair.Value.LastSeenTime >= RemoteTimeoutSeconds)
                {
                    if (expiredIds == null)
                    {
                        expiredIds = new List<long>();
                    }

                    expiredIds.Add(pair.Key);
                }
            }

            if (expiredIds == null)
            {
                return;
            }

            for (var index = 0; index < expiredIds.Count; index++)
            {
                var playerId = expiredIds[index];
                if (views.TryGetValue(playerId, out var view))
                {
                    view.Dispose();
                    views.Remove(playerId);
                }
            }
        }
    }
}
