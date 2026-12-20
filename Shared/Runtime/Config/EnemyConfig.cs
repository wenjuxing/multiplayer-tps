// 定义双端共用的敌人数值配置，禁止引用 Unity 或网络框架 API。
using System;

namespace FPSGame.Shared.Config
{
    // 保存 enemy_01 的生命、移动、感知、近战、尸体保留、刷新与命中胶囊参数。
    public sealed class EnemyConfig
    {
        // 当前版本唯一敌人类型键，与关卡刷新点 enemyId 和 EnemyCatalog 键一致。
        public const string DefaultEnemyId = "enemy_01";

        // 当前版本唯一敌人的默认配置，数值沿用 enemy_01 预制体现有值。
        public static EnemyConfig Default { get; } = new EnemyConfig(
            DefaultEnemyId, 100f, 2f, 5f, 10f, 1.5f, 1f, 1f, 3f, 2f, 2.5f, 5, 5f, 0.4f, 1.8f);

        // 敌人类型键，用于关卡刷新点与外观目录查找。
        public string EnemyId { get; }

        // 敌人满血时的血量上限。
        public float MaxHealth { get; }

        // 敌人的水平移动速度，单位为米每秒。
        public float MoveSpeed { get; }

        // 发现玩家的水平距离阈值，单位为米。
        public float DetectionRadius { get; }

        // 追击目标的最大水平距离，超出后放弃目标，单位为米。
        public float ChaseRadius { get; }

        // 近战攻击生效的水平距离，单位为米。
        public float AttackRange { get; }

        // 两次近战攻击之间的冷却时间，单位为秒。
        public float AttackCooldownSeconds { get; }

        // 每次近战攻击对玩家造成的伤害。
        public float AttackDamage { get; }

        // 敌人死亡后尸体保留在快照中的时间，单位为秒。
        public float CorpseLifetimeSeconds { get; }

        // 待机巡逻路径点到刷新点的水平距离，单位为米。
        public float PatrolRadius { get; }

        // 到达巡逻路径点后的等待时间，单位为秒。
        public float PatrolWaitSeconds { get; }

        // 世界中同时存活的敌人数量上限。
        public int MaxAliveEnemies { get; }

        // 两次补充生成之间的间隔，单位为秒。
        public float SpawnIntervalSeconds { get; }

        // 服务端命中检测与移动碰撞使用的敌人胶囊半径，单位为米。
        public float EnemyRadius { get; }

        // 服务端命中检测与移动碰撞使用的敌人胶囊高度，单位为米。
        public float EnemyHeight { get; }

        // 按给定数值创建敌人配置，外部通过 Default 或 TryGet 获取实例。
        private EnemyConfig(string enemyId, float maxHealth, float moveSpeed, float detectionRadius, float chaseRadius,
            float attackRange, float attackCooldownSeconds, float attackDamage, float corpseLifetimeSeconds,
            float patrolRadius, float patrolWaitSeconds, int maxAliveEnemies, float spawnIntervalSeconds,
            float enemyRadius, float enemyHeight)
        {
            EnemyId = enemyId;
            MaxHealth = maxHealth;
            MoveSpeed = moveSpeed;
            DetectionRadius = detectionRadius;
            ChaseRadius = chaseRadius;
            AttackRange = attackRange;
            AttackCooldownSeconds = attackCooldownSeconds;
            AttackDamage = attackDamage;
            CorpseLifetimeSeconds = corpseLifetimeSeconds;
            PatrolRadius = patrolRadius;
            PatrolWaitSeconds = patrolWaitSeconds;
            MaxAliveEnemies = maxAliveEnemies;
            SpawnIntervalSeconds = spawnIntervalSeconds;
            EnemyRadius = enemyRadius;
            EnemyHeight = enemyHeight;
        }

        // 按敌人类型键查找配置，v1 只有 enemy_01，未知类型返回失败且不使用硬编码数值兜底。
        public static bool TryGet(string enemyId, out EnemyConfig config)
        {
            if (string.Equals(enemyId, Default.EnemyId, StringComparison.Ordinal))
            {
                config = Default;
                return true;
            }

            config = null!;
            return false;
        }
    }
}
