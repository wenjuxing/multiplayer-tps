// 计算一次射击的最近命中结果，场景静态碰撞与存活玩家胶囊取最近交点。
using System;
using System.Collections.Generic;
using FPSGame.Server.World;
using FPSGame.Shared.Simulation;

namespace FPSGame.Server.Combat
{
    // 单次射击的命中结果，供开火处理器填充响应与结算伤害。
    public readonly struct HitResult
    {
        // 命中类型：0 未命中，1 命中玩家，2 命中场景。
        public readonly uint Hit;

        // 命中玩家编号，未命中玩家时为 0。
        public readonly long TargetId;

        // 命中点世界坐标，未命中时为射程终点。
        public readonly Vec3 Point;

        // 射线命中点距离，未命中时等于射程。
        public readonly float Distance;

        // 保存一次射击的命中结果。
        public HitResult(uint hit, long targetId, Vec3 point, float distance)
        {
            Hit = hit;
            TargetId = targetId;
            Point = point;
            Distance = distance;
        }
    }

    // 纯服务端命中检测，使用共享碰撞世界与玩家胶囊做射线求交。
    public static class HitDetection
    {
        // 沿单位方向求最近命中：先与静态场景求交，再与存活玩家胶囊求交并取最近者。
        public static HitResult Cast(Vec3 origin, Vec3 direction, float maxDistance, CollisionWorld world,
            IEnumerable<PlayerState> players, long shooterId)
        {
            var hit = 0u;
            var targetId = 0L;
            var distance = maxDistance;

            // 先求场景静态碰撞的最近交点。
            if (world.Raycast(origin, direction, maxDistance, out var sceneDistance))
            {
                hit = 2u;
                distance = sceneDistance;
            }

            // 玩家胶囊与竖直方向的共享胶囊一致，跳过射手本人与死亡玩家。
            var halfSegment = MathF.Max(0f, PlayerMotor.PlayerHeight * 0.5f - PlayerMotor.PlayerRadius);
            foreach (var player in players)
            {
                if (player.PlayerId == shooterId || !player.Alive)
                {
                    continue;
                }

                var start = player.Position - Vec3.Up * halfSegment;
                var end = player.Position + Vec3.Up * halfSegment;
                if (CollisionWorld.RaycastCapsule(origin, direction, start, end, PlayerMotor.PlayerRadius, distance, out var playerDistance) &&
                    (hit == 0u || playerDistance < distance))
                {
                    hit = 1u;
                    targetId = player.PlayerId;
                    distance = playerDistance;
                }
            }

            return new HitResult(hit, targetId, origin + direction * distance, distance);
        }
    }
}
