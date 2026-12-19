// 定义共享模拟使用的三维向量及其基础运算，禁止引用 Unity 或 Fantasy API。
using System;
using FPSGame.Shared.Level;

namespace FPSGame.Shared.Simulation
{
    // 不可变的三维向量，供客户端预测与服务端模拟共同使用。
    public readonly struct Vec3
    {
        // 零向量常量。
        public static readonly Vec3 Zero = new Vec3(0f, 0f, 0f);

        // 竖直向上的单位向量。
        public static readonly Vec3 Up = new Vec3(0f, 1f, 0f);

        // 向量 X 分量。
        public readonly float X;

        // 向量 Y 分量。
        public readonly float Y;

        // 向量 Z 分量。
        public readonly float Z;

        // 使用三个分量创建向量。
        public Vec3(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        // 向量长度平方，用于避免开方的比较。
        public float LengthSquared => X * X + Y * Y + Z * Z;

        // 向量长度。
        public float Length => MathF.Sqrt(LengthSquared);

        // 只保留水平分量，Y 置零。
        public Vec3 Horizontal => new Vec3(X, 0f, Z);

        // 向量相加。
        public static Vec3 operator +(Vec3 left, Vec3 right)
        {
            return new Vec3(left.X + right.X, left.Y + right.Y, left.Z + right.Z);
        }

        // 向量相减。
        public static Vec3 operator -(Vec3 left, Vec3 right)
        {
            return new Vec3(left.X - right.X, left.Y - right.Y, left.Z - right.Z);
        }

        // 向量取反。
        public static Vec3 operator -(Vec3 value)
        {
            return new Vec3(-value.X, -value.Y, -value.Z);
        }

        // 向量乘以标量。
        public static Vec3 operator *(Vec3 value, float scale)
        {
            return new Vec3(value.X * scale, value.Y * scale, value.Z * scale);
        }

        // 标量乘以向量。
        public static Vec3 operator *(float scale, Vec3 value)
        {
            return new Vec3(value.X * scale, value.Y * scale, value.Z * scale);
        }

        // 向量除以标量。
        public static Vec3 operator /(Vec3 value, float scale)
        {
            return new Vec3(value.X / scale, value.Y / scale, value.Z / scale);
        }

        // 计算两个向量的点积。
        public static float Dot(Vec3 left, Vec3 right)
        {
            return left.X * right.X + left.Y * right.Y + left.Z * right.Z;
        }

        // 计算两个向量的叉积。
        public static Vec3 Cross(Vec3 left, Vec3 right)
        {
            return new Vec3(
                left.Y * right.Z - left.Z * right.Y,
                left.Z * right.X - left.X * right.Z,
                left.X * right.Y - left.Y * right.X);
        }

        // 返回同方向的单位向量，长度过小时返回零向量。
        public static Vec3 Normalize(Vec3 value)
        {
            var lengthSquared = value.LengthSquared;
            if (lengthSquared <= 1e-12f)
            {
                return Zero;
            }

            return value * (1f / MathF.Sqrt(lengthSquared));
        }

        // 在两个向量之间按比例线性插值。
        public static Vec3 Lerp(Vec3 from, Vec3 to, float t)
        {
            return new Vec3(
                from.X + (to.X - from.X) * t,
                from.Y + (to.Y - from.Y) * t,
                from.Z + (to.Z - from.Z) * t);
        }

        // 用单位四元数旋转向量。
        public static Vec3 Rotate(Vec3 vector, float qx, float qy, float qz, float qw)
        {
            // 使用四元数旋转公式 v' = v + 2 * cross(q.xyz, cross(q.xyz, v) + q.w * v)
            var axis = new Vec3(qx, qy, qz);
            var cross = Cross(axis, vector);
            var offset = Cross(axis, cross + vector * qw) * 2f;
            return vector + offset;
        }

        // 用单位四元数的逆旋转向量。
        public static Vec3 InverseRotate(Vec3 vector, float qx, float qy, float qz, float qw)
        {
            // 单位四元数的逆等于共轭，虚部取反。
            return Rotate(vector, -qx, -qy, -qz, qw);
        }

        // 从关卡 JSON 坐标转换为模拟向量。
        public static Vec3 FromLevel(Vector3Data data)
        {
            return new Vec3(data.x, data.y, data.z);
        }

        // 输出保留三位小数的坐标文本，供日志使用。
        public override string ToString()
        {
            return $"({X:0.###},{Y:0.###},{Z:0.###})";
        }
    }
}
