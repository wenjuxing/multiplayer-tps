// 把共享关卡数据转换为服务端可直接使用的碰撞几何体。
using System;
using System.Collections.Generic;
using System.IO;
using FPSGame.Shared.Level;
using Vector3 = System.Numerics.Vector3;
using Quaternion = System.Numerics.Quaternion;

namespace FPSGame.Server.World
{
    // 服务端关卡碰撞集合，不依赖 Unity 类型。
    public sealed class LevelCollision
    {
        // 关卡名，来自 JSON 的 scene 字段。
        public string SceneName { get; }

        // 玩家出生点，使用世界坐标。
        public Vector3 Spawn { get; }

        // 静态盒体碰撞列表。
        public IReadOnlyList<CollisionBox> Boxes { get; }

        // 静态胶囊碰撞列表。
        public IReadOnlyList<CollisionCapsule> Capsules { get; }

        // 保存已经转换好的碰撞列表。
        public LevelCollision(string sceneName, Vector3 spawn, List<CollisionBox> boxes, List<CollisionCapsule> capsules)
        {
            SceneName = sceneName;
            Spawn = spawn;
            Boxes = boxes;
            Capsules = capsules;
        }

        // 校验共享数据并转换为世界空间碰撞体，数据不合法时抛出带索引的异常。
        public static LevelCollision FromLevel(LevelData data)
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

            var boxes = new List<CollisionBox>(data.boxes.Count);
            for (var index = 0; index < data.boxes.Count; index++)
            {
                var source = data.boxes[index];
                var center = CreateVector(source.cx, source.cy, source.cz, $"Box {index} center");
                var size = CreateVector(source.sx, source.sy, source.sz, $"Box {index} size");
                if (size.X <= 0f || size.Y <= 0f || size.Z <= 0f)
                {
                    throw new InvalidDataException($"Box {index} has a non-positive size.");
                }

                // 四元数必须归一化，避免碰撞计算出现缩放误差。
                var rotation = CreateRotation(source.qx, source.qy, source.qz, source.qw, $"Box {index} rotation");
                boxes.Add(new CollisionBox(center, size, rotation));
            }

            var capsules = new List<CollisionCapsule>(data.capsules.Count);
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

                var rotation = CreateRotation(source.qx, source.qy, source.qz, source.qw, $"Capsule {index} rotation");
                capsules.Add(new CollisionCapsule(center, source.radius, source.height, rotation));
            }

            var spawn = CreateVector(data.spawn.x, data.spawn.y, data.spawn.z, "Spawn");
            return new LevelCollision(data.scene, spawn, boxes, capsules);
        }

        // 创建并校验三维向量，拒绝 NaN 和无穷大。
        private static Vector3 CreateVector(float x, float y, float z, string label)
        {
            var value = new Vector3(x, y, z);
            if (!float.IsFinite(value.X) || !float.IsFinite(value.Y) || !float.IsFinite(value.Z))
            {
                throw new InvalidDataException($"{label} contains NaN or infinity.");
            }
            return value;
        }

        // 创建并归一化旋转四元数，零四元数视为无效数据。
        private static Quaternion CreateRotation(float x, float y, float z, float w, string label)
        {
            var rotation = new Quaternion(x, y, z, w);
            var lengthSquared = rotation.LengthSquared();
            if (!float.IsFinite(lengthSquared) || lengthSquared < 1e-8f)
            {
                throw new InvalidDataException($"{label} is not a valid quaternion.");
            }
            return Quaternion.Normalize(rotation);
        }
    }

    // 带旋转的盒体，保存中心和半尺寸，并预计算世界 AABB。
    public readonly struct CollisionBox
    {
        // 盒体中心的世界坐标。
        public Vector3 Center { get; }

        // 盒体三个轴上的半尺寸。
        public Vector3 HalfExtents { get; }

        // 盒体旋转，单位四元数。
        public Quaternion Rotation { get; }

        // 盒体在世界空间中的完整尺寸。
        public Vector3 Size => HalfExtents * 2f;

        // 旋转后包围盒的最小角点。
        public Vector3 Min { get; }

        // 旋转后包围盒的最大角点。
        public Vector3 Max { get; }

        // 根据中心、完整尺寸和旋转初始化盒体。
        public CollisionBox(Vector3 center, Vector3 size, Quaternion rotation)
        {
            Center = center;
            HalfExtents = size * 0.5f;
            Rotation = rotation;

            // 用三个局部轴计算旋转后 AABB 的半尺寸。
            var axisX = Vector3.Transform(Vector3.UnitX, rotation);
            var axisY = Vector3.Transform(Vector3.UnitY, rotation);
            var axisZ = Vector3.Transform(Vector3.UnitZ, rotation);
            var extent = new Vector3(
                MathF.Abs(axisX.X) * HalfExtents.X + MathF.Abs(axisY.X) * HalfExtents.Y + MathF.Abs(axisZ.X) * HalfExtents.Z,
                MathF.Abs(axisX.Y) * HalfExtents.X + MathF.Abs(axisY.Y) * HalfExtents.Y + MathF.Abs(axisZ.Y) * HalfExtents.Z,
                MathF.Abs(axisX.Z) * HalfExtents.X + MathF.Abs(axisY.Z) * HalfExtents.Y + MathF.Abs(axisZ.Z) * HalfExtents.Z);
            Min = center - extent;
            Max = center + extent;
        }

        // 把盒体局部坐标点转换到世界空间，供后续碰撞检测使用。
        public Vector3 TransformPoint(Vector3 localPoint)
        {
            return Vector3.Transform(localPoint, Rotation) + Center;
        }

        // 把世界坐标点转换到盒体局部空间，供后续碰撞检测使用。
        public Vector3 InverseTransformPoint(Vector3 worldPoint)
        {
            return Vector3.Transform(worldPoint - Center, Quaternion.Inverse(Rotation));
        }
    }

    // 沿本地 Y 轴延伸的胶囊，保存两个球心端点以便做扫掠检测。
    public readonly struct CollisionCapsule
    {
        // 胶囊中心的世界坐标。
        public Vector3 Center { get; }

        // 胶囊半径。
        public float Radius { get; }

        // 胶囊完整高度，包含两端半球。
        public float Height { get; }

        // 胶囊旋转，单位四元数。
        public Quaternion Rotation { get; }

        // 旋转后的胶囊轴方向。
        public Vector3 Axis { get; }

        // 胶囊下端球心。
        public Vector3 SegmentStart { get; }

        // 胶囊上端球心。
        public Vector3 SegmentEnd { get; }

        // 根据中心、半径、完整高度和旋转初始化胶囊。
        public CollisionCapsule(Vector3 center, float radius, float height, Quaternion rotation)
        {
            Center = center;
            Radius = radius;
            Height = height;
            Rotation = rotation;
            Axis = Vector3.Transform(Vector3.UnitY, rotation);

            // 胶囊高度小于直径时退化为球体，线段长度为 0。
            var halfSegment = MathF.Max(0f, height * 0.5f - radius);
            SegmentStart = center - Axis * halfSegment;
            SegmentEnd = center + Axis * halfSegment;
        }
    }
}
