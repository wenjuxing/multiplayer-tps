using System.Collections.Generic;

namespace FPSGame.Client
{
    // 按快照差集管理远端玩家视图的创建、插值更新与超时销毁。
    public sealed class EntityViewManager
    {
        // 远端玩家连续未出现在快照中的超时时间，单位为秒。
        private const float RemoteTimeoutSeconds = 2.0f;

        // 按玩家编号保存的远端视图。
        private readonly Dictionary<long, RemotePlayerView> views = new Dictionary<long, RemotePlayerView>();

        // 当前远端视图数量。
        public int ViewCount => views.Count;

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

                var view = new RemotePlayerView(player.PlayerId, player.X, player.Y, player.Z, player.Yaw);
                view.LastSeenTime = now;
                views.Add(player.PlayerId, view);
            }

            // 连续超过超时时间未出现的视图销毁并移出视图表。
            RemoveExpiredViews(now);
        }

        // 按渲染时刻用快照插值更新所有远端视图的位置与朝向。
        public void UpdateViews(SnapshotBuffer buffer, double renderTime)
        {
            if (buffer == null)
            {
                return;
            }

            foreach (var view in views.Values)
            {
                // 采样成功才更新变换，失败时保持最后一次有效位置，不做预测或外推。
                if (buffer.TrySamplePlayer(view.PlayerId, renderTime, out var sample))
                {
                    view.SetTransform(sample.X, sample.Y, sample.Z, sample.Yaw);
                }
            }
        }

        // 销毁全部远端视图并清空视图表，断线或停止运行时调用。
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
