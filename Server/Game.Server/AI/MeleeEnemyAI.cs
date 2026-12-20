// 驱动单个敌人的 30 Hz 状态机：待机巡逻、检测追击、近战攻击与简单避障移动。
using System;
using System.Collections.Generic;
using FPSGame.Server.World;
using FPSGame.Shared.AI;
using FPSGame.Shared.Simulation;

namespace FPSGame.Server.AI
{
    // 纯服务端敌人 AI，只依赖共享碰撞世界与玩家状态，不依赖引擎、寻路组件或网络框架。
    public static class MeleeEnemyAI
    {
        // 到达巡逻路径点的水平距离阈值，单位为米。
        private const float ArriveThreshold = 0.15f;

        // 前方障碍探测在敌人半径基础上额外延伸的距离，单位为米。
        private const float ObstacleLookAhead = 0.8f;

        // 障碍绕行尝试的旋转角度，单位为度，依次尝试左右 45° 与 90°。
        private static readonly float[] AvoidAnglesDegrees = { 45f, -45f, 90f, -90f };

        // 水平距离平方小于该值时视为与目标重合，保持当前朝向。
        private const float FacingEpsilonSquared = 1e-8f;

        // 更新一个存活敌人的目标选择、状态切换、移动与近战攻击。
        public static void Update(EnemyState enemy, float dt, double now, CollisionWorld world,
            IReadOnlyDictionary<long, PlayerState> players, Action<long, EnemyEventType> broadcastEvent,
            Action<EnemyState, PlayerState, double> applyAttack)
        {
            if (enemy.IsDead)
            {
                return;
            }

            // 先校验已有目标或重新选择侦测范围内最近的存活玩家。
            var target = SelectTarget(enemy, players);
            if (target == null)
            {
                // 没有目标时回到待机并按路径点巡逻。
                enemy.State = EnemyStateType.Idle;
                enemy.TargetPlayerId = 0;
                UpdatePatrol(enemy, dt, now, world);
                return;
            }

            enemy.TargetPlayerId = target.PlayerId;
            var offset = target.Position - enemy.Position;
            var horizontal = new Vec3(offset.X, 0f, offset.Z);
            var distance = horizontal.Length;

            // 目标进入攻击距离时面向目标，冷却结束后发动一次近战攻击。
            if (distance <= enemy.Config.AttackRange)
            {
                enemy.State = EnemyStateType.Attack;
                if (horizontal.LengthSquared > FacingEpsilonSquared)
                {
                    enemy.Yaw = MathF.Atan2(horizontal.X, horizontal.Z);
                }

                if (now >= enemy.NextAttackTime)
                {
                    enemy.NextAttackTime = now + enemy.Config.AttackCooldownSeconds;
                    broadcastEvent(enemy.EnemyId, EnemyEventType.Attack);
                    applyAttack(enemy, target, now);
                }

                return;
            }

            // 目标在攻击距离外时进入追击并朝目标直线移动。
            enemy.State = EnemyStateType.Chase;
            MoveTowards(enemy, dt, world, horizontal);
        }

        // 校验当前目标是否仍可追击，否则在侦测半径内选择最近的存活玩家。
        private static PlayerState? SelectTarget(EnemyState enemy, IReadOnlyDictionary<long, PlayerState> players)
        {
            // 当前目标仍存活且未超出追击半径时继续追击。
            if (enemy.TargetPlayerId != 0 &&
                players.TryGetValue(enemy.TargetPlayerId, out var current) &&
                current.Alive &&
                HorizontalDistanceSquared(enemy.Position, current.Position) <= enemy.Config.ChaseRadius * enemy.Config.ChaseRadius)
            {
                return current;
            }

            PlayerState? nearest = null;
            var bestDistanceSquared = enemy.Config.DetectionRadius * enemy.Config.DetectionRadius;
            foreach (var player in players.Values)
            {
                if (!player.Alive)
                {
                    continue;
                }

                var distanceSquared = HorizontalDistanceSquared(enemy.Position, player.Position);
                if (distanceSquared <= bestDistanceSquared)
                {
                    bestDistanceSquared = distanceSquared;
                    nearest = player;
                }
            }

            return nearest;
        }

        // 按路径点循环巡逻，到达路径点后等待配置时间再前往下一个路径点。
        private static void UpdatePatrol(EnemyState enemy, float dt, double now, CollisionWorld world)
        {
            if (enemy.PatrolWaypoints == null || enemy.PatrolWaypoints.Count == 0)
            {
                return;
            }

            // 等待时间未结束时原地待机。
            if (now < enemy.WaitUntilSeconds)
            {
                return;
            }

            var waypoint = enemy.PatrolWaypoints[enemy.PatrolIndex % enemy.PatrolWaypoints.Count];
            var offset = waypoint - enemy.Position;
            var horizontal = new Vec3(offset.X, 0f, offset.Z);
            var distance = horizontal.Length;
            if (distance <= ArriveThreshold)
            {
                // 到达路径点后记录等待结束时间并切换到下一个路径点。
                enemy.WaitUntilSeconds = now + enemy.Config.PatrolWaitSeconds;
                enemy.PatrolIndex = (enemy.PatrolIndex + 1) % enemy.PatrolWaypoints.Count;
                return;
            }

            MoveTowards(enemy, dt, world, horizontal);
        }

        // 朝水平目标方向移动，前方受阻时尝试左右绕行，并通过共享碰撞世界做碰撞推出。
        private static void MoveTowards(EnemyState enemy, float dt, CollisionWorld world, Vec3 toward)
        {
            var lengthSquared = toward.LengthSquared;
            if (lengthSquared <= FacingEpsilonSquared)
            {
                return;
            }

            var direction = toward * (1f / MathF.Sqrt(lengthSquared));

            // 前方有静态障碍时依次尝试左右 45° 与 90° 的候选方向，全部受阻则原地等待。
            if (IsBlocked(enemy, world, direction))
            {
                var found = false;
                for (var index = 0; index < AvoidAnglesDegrees.Length; index++)
                {
                    var candidate = RotateY(direction, AvoidAnglesDegrees[index] * (MathF.PI / 180f));
                    if (!IsBlocked(enemy, world, candidate))
                    {
                        direction = candidate;
                        found = true;
                        break;
                    }
                }

                if (!found)
                {
                    return;
                }
            }

            // 以固定移动速度推进并用共享碰撞世界推出静态碰撞。
            var delta = direction * (enemy.Config.MoveSpeed * dt);
            enemy.Position = world.Resolve(enemy.Position, delta, enemy.Config.EnemyRadius, enemy.Config.EnemyHeight);
            enemy.Yaw = MathF.Atan2(direction.X, direction.Z);
        }

        // 从敌人胶囊中心朝水平方向发射探测射线，判断前方是否有静态障碍。
        private static bool IsBlocked(EnemyState enemy, CollisionWorld world, Vec3 direction)
        {
            var probeDistance = enemy.Config.EnemyRadius + ObstacleLookAhead;
            return world.Raycast(enemy.Position, direction, probeDistance, out _);
        }

        // 绕 Y 轴旋转水平方向向量，旋转角为弧度，正值为向右转。
        private static Vec3 RotateY(Vec3 direction, float radians)
        {
            var sin = MathF.Sin(radians);
            var cos = MathF.Cos(radians);
            return new Vec3(direction.X * cos + direction.Z * sin, 0f, -direction.X * sin + direction.Z * cos);
        }

        // 计算两个位置在水平面上的距离平方，忽略高度差。
        private static float HorizontalDistanceSquared(Vec3 left, Vec3 right)
        {
            var dx = left.X - right.X;
            var dz = left.Z - right.Z;
            return dx * dx + dz * dz;
        }
    }
}
