// 按快照差集管理远端玩家与敌人视图的创建、插值更新、状态表现与销毁。
using System.Collections.Generic;
using FPSGame.Shared.AI;
using FPSGame.Shared.Config;
using FPSGame.Shared.Simulation;

namespace FPSGame.Client
{
    // 远端实体视图管理器，复用会话级角色与敌人资源创建和销毁视图。
    public sealed class EntityViewManager
    {
        // 远端玩家连续未出现在快照中的超时时间，单位为秒。
        private const float RemoteTimeoutSeconds = 2.0f;

        // 会话级资源加载器，创建玩家与敌人视图时复用其目录、武器与动画资源。
        private readonly CharacterAssetLoader assets;

        // 按玩家编号保存的远端视图。
        private readonly Dictionary<long, RemotePlayerView> views = new Dictionary<long, RemotePlayerView>();

        // 按敌人编号保存的远端敌人视图。
        private readonly Dictionary<long, RemoteEnemyView> enemyViews = new Dictionary<long, RemoteEnemyView>();

        // 当前远端玩家视图数量。
        public int ViewCount => views.Count;

        // 当前远端敌人视图数量。
        public int EnemyViewCount => enemyViews.Count;

        // 使用会话级资源加载器创建远端视图管理器。
        public EntityViewManager(CharacterAssetLoader assets)
        {
            this.assets = assets;
        }

        // 根据最新快照的玩家与敌人列表创建新视图、刷新出现时间，并销毁超时玩家与消失敌人。
        public void Apply(SnapshotFrame frame, long localPlayerId)
        {
            if (frame == null)
            {
                return;
            }

            // 以快照本地接收时间作为玩家出现时间基准，不依赖服务端时钟。
            var now = frame.ReceiveTime;
            var players = frame.Players;
            if (players != null)
            {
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
                    var view = new RemotePlayerView(player.PlayerId, assets, HeroConfig.Default,
                        player.X, player.Y, player.Z, player.Yaw);
                    view.LastSeenTime = now;
                    views.Add(player.PlayerId, view);
                }
            }

            ApplyEnemies(frame);

            // 连续超过超时时间未出现的远端玩家视图销毁并移出视图表。
            RemoveExpiredViews(now);
        }

        // 按最新快照的敌人列表创建或复用视图，并立即销毁不再出现的敌人视图。
        private void ApplyEnemies(SnapshotFrame frame)
        {
            var enemies = frame.Enemies;
            if (enemies != null)
            {
                // 未知敌人编号创建视图，已存在视图等待 UpdateViews 用插值采样刷新。
                for (var index = 0; index < enemies.Length; index++)
                {
                    var enemy = enemies[index];
                    if (enemyViews.ContainsKey(enemy.EnemyId))
                    {
                        continue;
                    }

                    var view = new RemoteEnemyView(enemy.EnemyId, assets, EnemyConfig.Default,
                        enemy.X, enemy.Y, enemy.Z, enemy.Yaw);
                    enemyViews.Add(enemy.EnemyId, view);
                }
            }

            // 快照中不再出现的敌人（包括尸体保留结束）立即销毁并移出视图表。
            if (enemyViews.Count == 0)
            {
                return;
            }

            List<long> removedIds = null;
            foreach (var pair in enemyViews)
            {
                if (!ContainsEnemy(enemies, pair.Key))
                {
                    if (removedIds == null)
                    {
                        removedIds = new List<long>();
                    }

                    removedIds.Add(pair.Key);
                }
            }

            if (removedIds == null)
            {
                return;
            }

            for (var index = 0; index < removedIds.Count; index++)
            {
                var enemyId = removedIds[index];
                if (enemyViews.TryGetValue(enemyId, out var view))
                {
                    view.Dispose();
                    enemyViews.Remove(enemyId);
                }
            }
        }

        // 判断最新快照的敌人列表中是否仍包含指定敌人。
        private static bool ContainsEnemy(EnemySnapshotData[] enemies, long enemyId)
        {
            if (enemies == null)
            {
                return false;
            }

            for (var index = 0; index < enemies.Length; index++)
            {
                if (enemies[index].EnemyId == enemyId)
                {
                    return true;
                }
            }

            return false;
        }

        // 按渲染时刻用快照插值更新所有远端玩家与敌人的位置、朝向、存活与动画状态。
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

            foreach (var view in enemyViews.Values)
            {
                // 敌人同样只在采样成功时更新，缺失采样保持最后一次有效位置。
                if (buffer.TrySampleEnemy(view.EnemyId, renderTime, out var sample))
                {
                    view.ApplySample(sample);
                }
            }
        }

        // 按服务端敌人事件驱动对应视图的攻击动画或受击、死亡特效，未知敌人事件静默忽略。
        public void HandleEnemyEvent(long enemyId, uint eventType, ShotEffects shotEffects)
        {
            if (!enemyViews.TryGetValue(enemyId, out var view))
            {
                return;
            }

            switch ((EnemyEventType)eventType)
            {
                case EnemyEventType.Attack:
                    view.PlayAttack();
                    break;
                case EnemyEventType.Hit:
                    shotEffects?.PlayEnemyHit(view.Position);
                    break;
                case EnemyEventType.Death:
                    shotEffects?.PlayEnemyDeath(view.Position);
                    break;
            }
        }

        // 销毁全部远端玩家与敌人视图并清空视图表，断线或停止运行时调用。
        public void Clear()
        {
            foreach (var view in views.Values)
            {
                view.Dispose();
            }

            views.Clear();

            foreach (var view in enemyViews.Values)
            {
                view.Dispose();
            }

            enemyViews.Clear();
        }

        // 销毁连续超时未出现的远端玩家视图，先收集编号再移除以避免遍历中修改字典。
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
