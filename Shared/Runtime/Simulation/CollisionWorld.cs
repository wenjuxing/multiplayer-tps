// 把共享关卡数据转换为静态碰撞世界，并提供胶囊与静态碰撞体的重叠、推出和轴分离扫掠。
using System;
using System.Collections.Generic;
using System.IO;
using FPSGame.Shared.Level;

namespace FPSGame.Shared.Simulation
{
    // 纯 C# 的静态碰撞世界，客户端与服务端使用同一份几何与算法。
    public sealed class CollisionWorld
    {
        // 判定接触时允许的深度容差，避免刚好接触被当作穿透。
        private const float OverlapTolerance = 1e-5f;

        // 推出后额外保留的微小间隙，防止浮点误差导致重复判定穿透。
        private const float PushOutMargin = 0.0005f;

        // 轴分离扫掠的二分次数，精度约为位移的 1/1024。
        private const int SweepIterations = 10;

        // 线段到盒体最近距离的三分搜索次数。
        private const int SegmentBoxIterations = 24;

        // 静态盒体碰撞列表。
        private readonly List<BoxCollider> boxes;

        // 静态胶囊碰撞列表。
        private readonly List<CapsuleCollider> capsules;

        // 关卡出生点，作为玩家初始位置。
        public Vec3 Spawn { get; }

        // 静态盒体数量。
        public int BoxCount => boxes.Count;

        // 静态胶囊数量。
        public int CapsuleCount => capsules.Count;

        // 保存已经转换好的碰撞列表。
        private CollisionWorld(Vec3 spawn, List<BoxCollider> boxes, List<CapsuleCollider> capsules)
        {
            Spawn = spawn;
            this.boxes = boxes;
            this.capsules = capsules;
        }

        // 校验共享关卡数据并构建碰撞世界，数据无效时抛出带索引的异常。
        public static CollisionWorld FromLevel(LevelData data)
        {
            if (data == null)
            {
                throw new ArgumentNullException(nameof(data));
            }

            if (string.IsNullOrWhiteSpace(data.scene))
            {
                throw new InvalidDataException("Level data has an empty scene name.");
            }

            if (data.boxes == null || data.capsules == null)
            {
                throw new InvalidDataException("Level data is missing boxes or capsules.");
            }

            // 转换静态盒体，尺寸必须为正。
            var resultBoxes = new List<BoxCollider>(data.boxes.Count);
            for (var index = 0; index < data.boxes.Count; index++)
            {
                var source = data.boxes[index];
                var center = CreateVector(source.cx, source.cy, source.cz, $"Box {index} center");
                var size = CreateVector(source.sx, source.sy, source.sz, $"Box {index} size");
                if (size.X <= 0f || size.Y <= 0f || size.Z <= 0f)
                {
                    throw new InvalidDataException($"Box {index} has a non-positive size.");
                }

                NormalizeRotation(source.qx, source.qy, source.qz, source.qw,
                    out var qx, out var qy, out var qz, out var qw, $"Box {index} rotation");

                // 预计算盒体的三个世界轴，便于在局部空间与旋转空间中转换。
                var axisX = Vec3.Rotate(new Vec3(1f, 0f, 0f), qx, qy, qz, qw);
                var axisY = Vec3.Rotate(new Vec3(0f, 1f, 0f), qx, qy, qz, qw);
                var axisZ = Vec3.Rotate(new Vec3(0f, 0f, 1f), qx, qy, qz, qw);
                resultBoxes.Add(new BoxCollider(center, size * 0.5f, axisX, axisY, axisZ));
            }

            // 转换静态胶囊，半径与高度必须为正。
            var resultCapsules = new List<CapsuleCollider>(data.capsules.Count);
            for (var index = 0; index < data.capsules.Count; index++)
            {
                var source = data.capsules[index];
                var center = CreateVector(source.cx, source.cy, source.cz, $"Capsule {index} center");
                if (!float.IsFinite(source.radius) || source.radius <= 0f)
                {
                    throw new InvalidDataException($"Capsule {index} has an invalid radius.");
                }

                if (!float.IsFinite(source.height) || source.height <= 0f)
                {
                    throw new InvalidDataException($"Capsule {index} has an invalid height.");
                }

                NormalizeRotation(source.qx, source.qy, source.qz, source.qw,
                    out var qx, out var qy, out var qz, out var qw, $"Capsule {index} rotation");
                var axis = Vec3.Rotate(new Vec3(0f, 1f, 0f), qx, qy, qz, qw);

                // 高度小于直径时退化为球体，线段长度为 0。
                var halfSegment = MathF.Max(0f, source.height * 0.5f - source.radius);
                resultCapsules.Add(new CapsuleCollider(center - axis * halfSegment, center + axis * halfSegment, source.radius));
            }

            var spawn = CreateVector(data.spawn.x, data.spawn.y, data.spawn.z, "Spawn");
            return new CollisionWorld(spawn, resultBoxes, resultCapsules);
        }

        // 判断竖直胶囊在指定位置是否与任意静态碰撞体重叠。
        public bool Overlaps(Vec3 position, float radius, float height)
        {
            // 胶囊的线段部分位于中心上下各半个线段长度处。
            var halfSegment = MathF.Max(0f, height * 0.5f - radius);
            var start = position - Vec3.Up * halfSegment;
            var end = position + Vec3.Up * halfSegment;

            // 与静态盒体比较线段到盒体的最短距离。
            var boxLimit = radius * radius - OverlapTolerance;
            for (var index = 0; index < boxes.Count; index++)
            {
                var distanceSquared = DistanceSquaredSegmentToBox(start, end, boxes[index], out _, out _);
                if (distanceSquared < boxLimit)
                {
                    return true;
                }
            }

            // 与静态胶囊比较两条线段的最短距离。
            for (var index = 0; index < capsules.Count; index++)
            {
                var capsule = capsules[index];
                var limit = radius + capsule.Radius;
                ClosestPointsBetweenSegments(start, end, capsule.Start, capsule.End, out var pointOnSegment, out var pointOnCapsule);
                if ((pointOnSegment - pointOnCapsule).LengthSquared < limit * limit - OverlapTolerance)
                {
                    return true;
                }
            }

            return false;
        }

        // 判断胶囊下方指定距离内是否有支撑面，用于贴地判定。
        public bool IsGrounded(Vec3 position, float radius, float height, float probeDistance)
        {
            return Overlaps(position - Vec3.Up * probeDistance, radius, height);
        }

        // 用单位方向射线查找最近静态碰撞交点，命中距离不超过 maxDistance 时返回 true。
        public bool Raycast(Vec3 origin, Vec3 direction, float maxDistance, out float distance)
        {
            var best = maxDistance;
            var hit = false;

            // 依次与静态盒体求交，只保留更近的交点。
            for (var index = 0; index < boxes.Count; index++)
            {
                if (RaycastBox(origin, direction, boxes[index], best, out var boxDistance) &&
                    (!hit || boxDistance < best))
                {
                    best = boxDistance;
                    hit = true;
                }
            }

            // 依次与静态胶囊求交，只保留更近的交点。
            for (var index = 0; index < capsules.Count; index++)
            {
                var capsule = capsules[index];
                if (RaycastCapsule(origin, direction, capsule.Start, capsule.End, capsule.Radius, best, out var capsuleDistance) &&
                    (!hit || capsuleDistance < best))
                {
                    best = capsuleDistance;
                    hit = true;
                }
            }

            distance = best;
            return hit;
        }

        // 用单位方向射线检测线段胶囊，返回交点距离不大于 maxDistance 的最近解。
        public static bool RaycastCapsule(Vec3 origin, Vec3 direction, Vec3 start, Vec3 end, float radius, float maxDistance, out float distance)
        {
            distance = 0f;
            if (maxDistance < 0f)
            {
                return false;
            }

            // 起点已在胶囊内时最近交点距离为 0。
            if (DistanceSquaredPointToSegment(origin, start, end) <= radius * radius)
            {
                return true;
            }

            var axis = end - start;
            var axisLengthSquared = axis.LengthSquared;
            var originOffset = origin - start;
            var axisDotDirection = Vec3.Dot(axis, direction);
            var axisDotOrigin = Vec3.Dot(axis, originOffset);
            var directionDotOrigin = Vec3.Dot(direction, originOffset);
            var originLengthSquared = originOffset.LengthSquared;

            var best = maxDistance;
            var hit = false;

            // 求射线与无限长圆柱侧面的交点，射线平行于胶囊轴时退化跳过。
            var a = axisLengthSquared - axisDotDirection * axisDotDirection;
            var b = axisLengthSquared * directionDotOrigin - axisDotOrigin * axisDotDirection;
            var c = axisLengthSquared * originLengthSquared - axisDotOrigin * axisDotOrigin - radius * radius * axisLengthSquared;
            var discriminant = b * b - a * c;
            if (a > 1e-8f && discriminant >= 0f)
            {
                var t = (-b - MathF.Sqrt(discriminant)) / a;
                var axisPosition = axisDotOrigin + t * axisDotDirection;
                if (t >= 0f && t <= best && axisPosition >= 0f && axisPosition <= axisLengthSquared)
                {
                    best = t;
                    hit = true;
                }
            }

            // 再与两端球体求交，取更近的合法交点。
            if (RaycastSphere(origin, direction, start, radius, out var startDistance) && startDistance <= best)
            {
                best = startDistance;
                hit = true;
            }

            if (RaycastSphere(origin, direction, end, radius, out var endDistance) && endDistance <= best)
            {
                best = endDistance;
                hit = true;
            }

            distance = best;
            return hit;
        }

        // 对旋转盒体在局部空间做 slab 求交，命中时输出进入距离。
        private static bool RaycastBox(Vec3 origin, Vec3 direction, BoxCollider box, float maxDistance, out float distance)
        {
            distance = 0f;
            var localOrigin = box.InverseTransformPoint(origin);
            var localDirection = box.InverseTransformDirection(direction);
            var halfExtents = box.HalfExtents;

            var tMin = 0f;
            var tMax = maxDistance;
            if (!ClipSlab(localOrigin.X, localDirection.X, halfExtents.X, ref tMin, ref tMax) ||
                !ClipSlab(localOrigin.Y, localDirection.Y, halfExtents.Y, ref tMin, ref tMax) ||
                !ClipSlab(localOrigin.Z, localDirection.Z, halfExtents.Z, ref tMin, ref tMax))
            {
                return false;
            }

            distance = tMin;
            return true;
        }

        // 用单个轴上的 slab 区间收缩射线参数范围，区间为空时返回 false。
        private static bool ClipSlab(float origin, float direction, float halfExtent, ref float tMin, ref float tMax)
        {
            // 射线平行于该轴时，起点必须落在盒体范围内。
            if (MathF.Abs(direction) < 1e-8f)
            {
                return MathF.Abs(origin) <= halfExtent;
            }

            var inverse = 1f / direction;
            var t1 = (-halfExtent - origin) * inverse;
            var t2 = (halfExtent - origin) * inverse;
            if (t1 > t2)
            {
                var swap = t1;
                t1 = t2;
                t2 = swap;
            }

            if (t1 > tMin)
            {
                tMin = t1;
            }

            if (t2 < tMax)
            {
                tMax = t2;
            }

            return tMin <= tMax;
        }

        // 求射线与球体的最近正向交点距离，起点在球外时只有较小根有效。
        private static bool RaycastSphere(Vec3 origin, Vec3 direction, Vec3 center, float radius, out float distance)
        {
            var offset = origin - center;
            var b = Vec3.Dot(offset, direction);
            var c = offset.LengthSquared - radius * radius;
            var discriminant = b * b - c;
            if (discriminant < 0f)
            {
                distance = 0f;
                return false;
            }

            var t = -b - MathF.Sqrt(discriminant);
            if (t < 0f)
            {
                distance = 0f;
                return false;
            }

            distance = t;
            return true;
        }

        // 计算点到线段的最短距离平方。
        private static float DistanceSquaredPointToSegment(Vec3 point, Vec3 start, Vec3 end)
        {
            var segment = end - start;
            var lengthSquared = segment.LengthSquared;
            if (lengthSquared <= 1e-12f)
            {
                return (point - start).LengthSquared;
            }

            var t = Math.Clamp(Vec3.Dot(point - start, segment) / lengthSquared, 0f, 1f);
            var closest = start + segment * t;
            return (point - closest).LengthSquared;
        }

        // 把胶囊从 position 沿 delta 移动并推出静态碰撞，返回修正后的位置。
        public Vec3 Resolve(Vec3 position, Vec3 delta, float radius, float height)
        {
            // 先处理起点已经重叠的情况，避免轴扫掠无法离开碰撞体。
            var current = Depenetrate(position, radius, height);

            // 按 Y、X、Z 轴依次扫掠，单轴受阻时其余轴仍可移动形成贴墙滑动。
            current = SweepAxis(current, delta, 1, radius, height);
            current = SweepAxis(current, delta, 0, radius, height);
            current = SweepAxis(current, delta, 2, radius, height);
            return current;
        }

        // 沿指定轴扫掠位移，遇到碰撞时用二分搜索停在接触点之前。
        private Vec3 SweepAxis(Vec3 position, Vec3 delta, int axis, float radius, float height)
        {
            var amount = GetComponent(delta, axis);
            if (MathF.Abs(amount) < 1e-6f)
            {
                return position;
            }

            // 目标位置没有重叠时直接移动。
            var candidate = WithComponent(position, axis, GetComponent(position, axis) + amount);
            if (!Overlaps(candidate, radius, height))
            {
                return candidate;
            }

            // 起始位置若仍然重叠则不再移动，交由下一次推出处理。
            if (Overlaps(position, radius, height))
            {
                return position;
            }

            // 凸体沿直线的重叠区间是连续的，二分搜索找到最远的未重叠位置。
            var safe = 0f;
            var blocked = amount;
            for (var iteration = 0; iteration < SweepIterations; iteration++)
            {
                var middle = (safe + blocked) * 0.5f;
                var test = WithComponent(position, axis, GetComponent(position, axis) + middle);
                if (Overlaps(test, radius, height))
                {
                    blocked = middle;
                }
                else
                {
                    safe = middle;
                }
            }

            return WithComponent(position, axis, GetComponent(position, axis) + safe);
        }

        // 迭代把胶囊推出所有静态碰撞体，返回分离后的位置。
        private Vec3 Depenetrate(Vec3 position, float radius, float height)
        {
            var current = position;
            var halfSegment = MathF.Max(0f, height * 0.5f - radius);

            for (var iteration = 0; iteration < 4; iteration++)
            {
                var changed = false;
                var start = current - Vec3.Up * halfSegment;
                var end = current + Vec3.Up * halfSegment;

                // 处理与静态盒体的穿透。
                for (var index = 0; index < boxes.Count; index++)
                {
                    var distanceSquared = DistanceSquaredSegmentToBox(start, end, boxes[index], out var pointOnSegment, out var pointOnBox);
                    if (distanceSquared >= radius * radius - OverlapTolerance)
                    {
                        continue;
                    }

                    var distance = MathF.Sqrt(MathF.Max(0f, distanceSquared));
                    var normal = distance > 1e-5f ? (pointOnSegment - pointOnBox) / distance : Vec3.Up;
                    current = current + normal * (radius - distance + PushOutMargin);
                    changed = true;
                    start = current - Vec3.Up * halfSegment;
                    end = current + Vec3.Up * halfSegment;
                }

                // 处理与静态胶囊的穿透。
                for (var index = 0; index < capsules.Count; index++)
                {
                    var capsule = capsules[index];
                    var limit = radius + capsule.Radius;
                    ClosestPointsBetweenSegments(start, end, capsule.Start, capsule.End, out var pointOnSegment, out var pointOnCapsule);
                    var offset = pointOnSegment - pointOnCapsule;
                    var distanceSquared = offset.LengthSquared;
                    if (distanceSquared >= limit * limit - OverlapTolerance)
                    {
                        continue;
                    }

                    var distance = MathF.Sqrt(MathF.Max(0f, distanceSquared));
                    var normal = distance > 1e-5f ? offset / distance : Vec3.Up;
                    current = current + normal * (limit - distance + PushOutMargin);
                    changed = true;
                    start = current - Vec3.Up * halfSegment;
                    end = current + Vec3.Up * halfSegment;
                }

                if (!changed)
                {
                    break;
                }
            }

            return current;
        }

        // 计算线段到旋转盒体的最短距离平方，并输出两侧最近点。
        private static float DistanceSquaredSegmentToBox(Vec3 start, Vec3 end, BoxCollider box, out Vec3 pointOnSegment, out Vec3 pointOnBox)
        {
            var localStart = box.InverseTransformPoint(start);
            var localEnd = box.InverseTransformPoint(end);

            // 点到盒体的距离沿线段是凸函数，用三分搜索找到最近参数。
            var low = 0f;
            var high = 1f;
            for (var iteration = 0; iteration < SegmentBoxIterations; iteration++)
            {
                var first = low + (high - low) / 3f;
                var second = high - (high - low) / 3f;
                var firstDistance = SquaredDistancePointToBox(Vec3.Lerp(localStart, localEnd, first), box.HalfExtents);
                var secondDistance = SquaredDistancePointToBox(Vec3.Lerp(localStart, localEnd, second), box.HalfExtents);
                if (firstDistance < secondDistance)
                {
                    high = second;
                }
                else
                {
                    low = first;
                }
            }

            var t = (low + high) * 0.5f;
            var localPoint = Vec3.Lerp(localStart, localEnd, t);
            var localClosest = ClampToBox(localPoint, box.HalfExtents);
            pointOnSegment = box.TransformPoint(localPoint);
            pointOnBox = box.TransformPoint(localClosest);
            return (pointOnSegment - pointOnBox).LengthSquared;
        }

        // 计算点到轴对齐盒体的最短距离平方。
        private static float SquaredDistancePointToBox(Vec3 point, Vec3 halfExtents)
        {
            var dx = MathF.Max(MathF.Abs(point.X) - halfExtents.X, 0f);
            var dy = MathF.Max(MathF.Abs(point.Y) - halfExtents.Y, 0f);
            var dz = MathF.Max(MathF.Abs(point.Z) - halfExtents.Z, 0f);
            return dx * dx + dy * dy + dz * dz;
        }

        // 把局部空间中的点夹取到盒体范围内。
        private static Vec3 ClampToBox(Vec3 point, Vec3 halfExtents)
        {
            return new Vec3(
                Math.Clamp(point.X, -halfExtents.X, halfExtents.X),
                Math.Clamp(point.Y, -halfExtents.Y, halfExtents.Y),
                Math.Clamp(point.Z, -halfExtents.Z, halfExtents.Z));
        }

        // 计算两条线段之间的最近点对，平行或退化时返回端点投影。
        private static void ClosestPointsBetweenSegments(Vec3 start1, Vec3 end1, Vec3 start2, Vec3 end2, out Vec3 point1, out Vec3 point2)
        {
            var direction1 = end1 - start1;
            var direction2 = end2 - start2;
            var offset = start1 - start2;
            var a = Vec3.Dot(direction1, direction1);
            var e = Vec3.Dot(direction2, direction2);
            var f = Vec3.Dot(direction2, offset);
            float s;
            float t;

            // 两条线段都退化为点时直接返回端点。
            if (a <= 1e-8f && e <= 1e-8f)
            {
                point1 = start1;
                point2 = start2;
                return;
            }

            if (a <= 1e-8f)
            {
                s = 0f;
                t = Clamp01(f / e);
            }
            else
            {
                var c = Vec3.Dot(direction1, offset);
                if (e <= 1e-8f)
                {
                    t = 0f;
                    s = Clamp01(-c / a);
                }
                else
                {
                    var b = Vec3.Dot(direction1, direction2);
                    var denominator = a * e - b * b;
                    s = denominator > 1e-8f ? Clamp01((b * f - c * e) / denominator) : 0f;
                    t = (b * s + f) / e;

                    // 参数越界时把另一端夹取到线段范围内重新求解。
                    if (t < 0f)
                    {
                        t = 0f;
                        s = Clamp01(-c / a);
                    }
                    else if (t > 1f)
                    {
                        t = 1f;
                        s = Clamp01((b - c) / a);
                    }
                }
            }

            point1 = start1 + direction1 * s;
            point2 = start2 + direction2 * t;
        }

        // 把数值限制在 0 到 1 之间。
        private static float Clamp01(float value)
        {
            if (value < 0f)
            {
                return 0f;
            }

            return value > 1f ? 1f : value;
        }

        // 创建并校验三维向量，拒绝 NaN 与无穷大。
        private static Vec3 CreateVector(float x, float y, float z, string label)
        {
            if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(z))
            {
                throw new InvalidDataException($"{label} contains NaN or infinity.");
            }

            return new Vec3(x, y, z);
        }

        // 校验并归一化四元数，零四元数视为无效数据。
        private static void NormalizeRotation(float x, float y, float z, float w,
            out float nx, out float ny, out float nz, out float nw, string label)
        {
            var lengthSquared = x * x + y * y + z * z + w * w;
            if (!float.IsFinite(lengthSquared) || lengthSquared < 1e-8f)
            {
                throw new InvalidDataException($"{label} is not a valid quaternion.");
            }

            var scale = 1f / MathF.Sqrt(lengthSquared);
            nx = x * scale;
            ny = y * scale;
            nz = z * scale;
            nw = w * scale;
        }

        // 读取向量的指定轴分量。
        private static float GetComponent(Vec3 value, int axis)
        {
            return axis == 0 ? value.X : axis == 1 ? value.Y : value.Z;
        }

        // 返回替换指定轴分量后的新向量。
        private static Vec3 WithComponent(Vec3 value, int axis, float component)
        {
            if (axis == 0)
            {
                return new Vec3(component, value.Y, value.Z);
            }

            return axis == 1 ? new Vec3(value.X, component, value.Z) : new Vec3(value.X, value.Y, component);
        }

        // 保存旋转盒体的中心、半尺寸与三个世界轴。
        private readonly struct BoxCollider
        {
            // 盒体中心的世界坐标。
            private readonly Vec3 center;

            // 三个世界轴方向上的半尺寸基准。
            private readonly Vec3 axisX;

            // 盒体本地 Y 轴对应的世界方向。
            private readonly Vec3 axisY;

            // 盒体本地 Z 轴对应的世界方向。
            private readonly Vec3 axisZ;

            // 盒体三个轴上的半尺寸。
            public readonly Vec3 HalfExtents;

            // 使用中心、半尺寸和世界轴创建盒体。
            public BoxCollider(Vec3 center, Vec3 halfExtents, Vec3 axisX, Vec3 axisY, Vec3 axisZ)
            {
                this.center = center;
                HalfExtents = halfExtents;
                this.axisX = axisX;
                this.axisY = axisY;
                this.axisZ = axisZ;
            }

            // 把世界坐标点转换到盒体局部空间。
            public Vec3 InverseTransformPoint(Vec3 worldPoint)
            {
                var offset = worldPoint - center;
                return new Vec3(Vec3.Dot(offset, axisX), Vec3.Dot(offset, axisY), Vec3.Dot(offset, axisZ));
            }

            // 把世界空间方向转换到盒体局部空间，不包含平移。
            public Vec3 InverseTransformDirection(Vec3 worldDirection)
            {
                return new Vec3(Vec3.Dot(worldDirection, axisX), Vec3.Dot(worldDirection, axisY), Vec3.Dot(worldDirection, axisZ));
            }

            // 把盒体局部坐标点转换到世界空间。
            public Vec3 TransformPoint(Vec3 localPoint)
            {
                return center + axisX * localPoint.X + axisY * localPoint.Y + axisZ * localPoint.Z;
            }
        }

        // 保存静态胶囊的线段端点与半径。
        private readonly struct CapsuleCollider
        {
            // 胶囊下端球心的世界坐标。
            public readonly Vec3 Start;

            // 胶囊上端球心的世界坐标。
            public readonly Vec3 End;

            // 胶囊半径。
            public readonly float Radius;

            // 使用线段端点与半径创建胶囊。
            public CapsuleCollider(Vec3 start, Vec3 end, float radius)
            {
                Start = start;
                End = end;
                Radius = radius;
            }
        }
    }
}
