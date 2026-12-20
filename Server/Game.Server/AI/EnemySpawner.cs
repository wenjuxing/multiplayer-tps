// 管理服务端敌人刷新点、初始生成、周期补充、AI 更新与尸体移除。
using System;
using System.Collections.Generic;
using Fantasy;
using FPSGame.Server.World;
using FPSGame.Shared.AI;
using FPSGame.Shared.Config;
using FPSGame.Shared.Level;
using FPSGame.Shared.Simulation;

namespace FPSGame.Server.AI
{
    // 敌人刷新与更新器，只在 Game Scene 逻辑线程内由 WorldSimulation 每 tick 调用。
    public sealed class EnemySpawner
    {
        // 一个有效刷新点解析后的配置、胶囊中心与巡逻路径点。
        private sealed class SpawnPoint
        {
            // 该刷新点使用的敌人配置。
            public EnemyConfig Config = EnemyConfig.Default;

            // 刷新点对应的敌人胶囊中心位置。
            public Vec3 Center;

            // 刷新点周围的待机巡逻路径点。
            public Vec3[] Waypoints = Array.Empty<Vec3>();
        }

        // 共享碰撞世界，用于出生位置脱困与移动碰撞。
        private readonly CollisionWorld world;

        // 通过配置校验的刷新点列表。
        private readonly List<SpawnPoint> spawnPoints = new List<SpawnPoint>();

        // 当前世界中的敌人列表，包含死亡尸体。
        private readonly List<EnemyState> enemies = new List<EnemyState>();

        // 广播敌人事件的回调，由 WorldSimulation 提供。
        private readonly Action<long, EnemyEventType> broadcastEvent;

        // 结算敌人近战伤害的回调，由 WorldSimulation 提供。
        private readonly Action<EnemyState, PlayerState, double> applyAttack;

        // 下一个分配的敌人编号。
        private long nextEnemyId = 1;

        // 下一个使用的刷新点索引，实现刷新点轮换。
        private int nextSpawnIndex;

        // 距离上次生成累计的时间，单位为秒。
        private float spawnTimer;

        // 当前世界中的全部敌人，供快照与命中查找使用。
        public IReadOnlyList<EnemyState> Enemies => enemies;

        // 解析刷新点并立即生成第一名敌人；没有刷新点或配置时保持空列表。
        public EnemySpawner(CollisionWorld world, IReadOnlyList<EnemySpawnData>? spawnPoints,
            Action<long, EnemyEventType> broadcastEvent, Action<EnemyState, PlayerState, double> applyAttack)
        {
            this.world = world ?? throw new ArgumentNullException(nameof(world));
            this.broadcastEvent = broadcastEvent ?? throw new ArgumentNullException(nameof(broadcastEvent));
            this.applyAttack = applyAttack ?? throw new ArgumentNullException(nameof(applyAttack));

            if (spawnPoints == null || spawnPoints.Count == 0)
            {
                Log.Warning("[Enemy] 关卡没有敌人刷新点，敌人刷新已禁用");
                return;
            }

            // 逐个解析刷新点，未知敌人类型记录警告后跳过。
            for (var index = 0; index < spawnPoints.Count; index++)
            {
                var spawn = spawnPoints[index];
                if (spawn == null || !EnemyConfig.TryGet(spawn.enemyId, out var config))
                {
                    var enemyId = spawn != null ? spawn.enemyId : string.Empty;
                    Log.Warning($"[Enemy] 未知敌人类型 enemyId={enemyId}，跳过刷新点 index={index}");
                    continue;
                }

                var ground = new Vec3(spawn.x, spawn.y, spawn.z);
                var halfHeight = config.EnemyHeight * 0.5f;

                // 把胶囊中心放到刷新点上方并推出地面，避免出生时嵌入静态碰撞。
                var center = this.world.Resolve(ground + Vec3.Up * halfHeight, Vec3.Zero, config.EnemyRadius, config.EnemyHeight);
                var radius = config.PatrolRadius;
                var waypoints = new[]
                {
                    center + new Vec3(radius, 0f, radius),
                    center + new Vec3(radius, 0f, -radius),
                    center + new Vec3(-radius, 0f, -radius),
                    center + new Vec3(-radius, 0f, radius)
                };
                this.spawnPoints.Add(new SpawnPoint { Config = config, Center = center, Waypoints = waypoints });
            }

            if (this.spawnPoints.Count == 0)
            {
                Log.Warning("[Enemy] 没有可用的敌人刷新点，敌人刷新已禁用");
                return;
            }

            // 开局立即生成第一名敌人，之后按刷新间隔补充。
            SpawnNext();
        }

        // 按配置间隔补充敌人并更新所有存活敌人，最后移除超过尸体保留时间的死亡敌人。
        public void Tick(float dt, double now, IReadOnlyDictionary<long, PlayerState> players)
        {
            if (spawnPoints.Count > 0)
            {
                var interval = EnemyConfig.Default.SpawnIntervalSeconds;
                spawnTimer += dt;
                while (spawnTimer >= interval)
                {
                    spawnTimer -= interval;
                    if (CountAliveEnemies() < EnemyConfig.Default.MaxAliveEnemies)
                    {
                        SpawnNext();
                    }
                }
            }

            // 逐个更新存活敌人；待机、追击与攻击都由 MeleeEnemyAI 决定。
            for (var index = 0; index < enemies.Count; index++)
            {
                var enemy = enemies[index];
                if (!enemy.IsDead)
                {
                    MeleeEnemyAI.Update(enemy, dt, now, world, players, broadcastEvent, applyAttack);
                }
            }

            // 倒序移除尸体保留时间已到的敌人，记录移除日志。
            for (var index = enemies.Count - 1; index >= 0; index--)
            {
                var enemy = enemies[index];
                if (enemy.IsDead && now >= enemy.CorpseRemoveAtSeconds)
                {
                    Log.Info($"[Enemy] remove enemy={enemy.EnemyId}");
                    enemies.RemoveAt(index);
                }
            }
        }

        // 按敌人编号查找当前世界中的敌人，供命中结算使用。
        public bool TryGetEnemy(long enemyId, out EnemyState enemy)
        {
            for (var index = 0; index < enemies.Count; index++)
            {
                if (enemies[index].EnemyId == enemyId)
                {
                    enemy = enemies[index];
                    return true;
                }
            }

            enemy = null!;
            return false;
        }

        // 按刷新点轮换生成一个敌人并记录 spawn 日志。
        private void SpawnNext()
        {
            var point = spawnPoints[nextSpawnIndex];
            nextSpawnIndex = (nextSpawnIndex + 1) % spawnPoints.Count;
            var enemy = new EnemyState
            {
                EnemyId = nextEnemyId++,
                Config = point.Config,
                Position = point.Center,
                SpawnCenter = point.Center,
                Yaw = 0f,
                Health = point.Config.MaxHealth,
                State = EnemyStateType.Idle,
                PatrolWaypoints = point.Waypoints,
                PatrolIndex = 0,
                WaitUntilSeconds = 0.0,
                NextAttackTime = 0.0,
                CorpseRemoveAtSeconds = 0.0
            };
            enemies.Add(enemy);
            Log.Info($"[Enemy] spawn enemy={enemy.EnemyId} type={enemy.Config.EnemyId} pos={enemy.Position}");
        }

        // 统计当前未死亡敌人数量，用于生成上限判断。
        private int CountAliveEnemies()
        {
            var alive = 0;
            for (var index = 0; index < enemies.Count; index++)
            {
                if (!enemies[index].IsDead)
                {
                    alive++;
                }
            }

            return alive;
        }
    }
}
