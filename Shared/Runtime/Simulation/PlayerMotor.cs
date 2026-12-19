// 计算玩家在共享移动规则下的位置与速度，客户端预测与服务端模拟共用同一套逻辑。
using System;

namespace FPSGame.Shared.Simulation
{
    // 提供固定步长的角色移动、重力贴地、台阶与碰撞处理。
    public static class PlayerMotor
    {
        // 地面有输入时的水平加速度，单位为米每二次方秒。
        public const float GroundAcceleration = 40f;

        // 地面无输入时的水平摩擦减速度，单位为米每二次方秒。
        public const float GroundFriction = 40f;

        // 空中有输入时的水平加速度，单位为米每二次方秒。
        public const float AirAcceleration = 10f;

        // 玩家胶囊半径，单位为米。
        public const float PlayerRadius = 0.4f;

        // 玩家胶囊完整高度，单位为米。
        public const float PlayerHeight = 1.8f;

        // 可直接抬升的最大台阶高度，单位为米。
        public const float StepHeight = 0.35f;

        // 贴地判定的向下探测距离，单位为米。
        public const float GroundProbeDistance = 0.03f;

        // 判定位移发生变化的容差，避免浮点噪声误触发台阶。
        private const float MoveEpsilon = 1e-4f;

        // 根据视角与输入分量计算世界空间移动方向，长度超过 1 时截断。
        public static Vec3 ComputeWishDirection(float yaw, float moveX, float moveZ)
        {
            // 与 Unity 一致：Yaw 为绕 Y 轴弧度，0 朝向 +Z，正值向右转。
            var sin = MathF.Sin(yaw);
            var cos = MathF.Cos(yaw);
            var right = new Vec3(cos, 0f, -sin);
            var forward = new Vec3(sin, 0f, cos);
            var wish = right * moveX + forward * moveZ;
            var lengthSquared = wish.LengthSquared;
            if (lengthSquared > 1f)
            {
                wish = wish * (1f / MathF.Sqrt(lengthSquared));
            }

            return wish;
        }

        // 按固定步长推进一次玩家移动，返回新位置、新速度与是否贴地。
        public static void Step(Vec3 position, Vec3 velocity, float dt, Vec3 wishDir, bool run, CollisionWorld world,
            out Vec3 newPosition, out Vec3 newVelocity, out bool grounded)
        {
            // 水平期望方向去掉竖直分量并限幅。
            var wish = wishDir.Horizontal;
            var wishLengthSquared = wish.LengthSquared;
            if (wishLengthSquared > 1f)
            {
                wish = wish * (1f / MathF.Sqrt(wishLengthSquared));
                wishLengthSquared = wish.LengthSquared;
            }

            var radius = PlayerRadius;
            var height = PlayerHeight;

            // 起点是否贴地决定本次使用的加减速与竖直速度规则。
            var wasGrounded = world.IsGrounded(position, radius, height, GroundProbeDistance);
            var targetSpeed = run ? GameConstants.RunSpeed : GameConstants.WalkSpeed;
            var targetHorizontal = wish * targetSpeed;
            var horizontal = new Vec3(velocity.X, 0f, velocity.Z);

            // 地面有输入时加速、无输入时摩擦减速；空中只做有限加速，不施加摩擦。
            if (wasGrounded)
            {
                var rate = wishLengthSquared > 0f ? GroundAcceleration : GroundFriction;
                horizontal = MoveTowards(horizontal, targetHorizontal, rate * dt);
            }
            else if (wishLengthSquared > 0f)
            {
                horizontal = MoveTowards(horizontal, targetHorizontal, AirAcceleration * dt);
            }

            // 贴地时保持向下贴地速度，离地或向上运动时叠加重力。
            var verticalVelocity = velocity.Y;
            if (wasGrounded && verticalVelocity <= 0f)
            {
                verticalVelocity = GameConstants.GroundStick;
            }
            else
            {
                verticalVelocity += GameConstants.Gravity * dt;
            }

            // 先做水平移动。
            var horizontalDelta = horizontal * dt;
            var flatPosition = world.Resolve(position, horizontalDelta, radius, height);
            var finalPosition = flatPosition;
            var flatProgress = (flatPosition - position).Horizontal.Length;
            var desiredProgress = horizontalDelta.Horizontal.Length;

            // 贴地且水平移动被阻挡时尝试抬升台阶。
            if (wasGrounded && desiredProgress > MoveEpsilon && flatProgress < desiredProgress - MoveEpsilon)
            {
                // 依次抬升、水平移动和下落，只有落在台阶高度内且前进更多才接受。
                var raised = world.Resolve(position, new Vec3(0f, StepHeight, 0f), radius, height);
                var raisedAmount = raised.Y - position.Y;
                if (raisedAmount > MoveEpsilon)
                {
                    var steppedHorizontal = world.Resolve(raised, horizontalDelta, radius, height);
                    var dropped = world.Resolve(steppedHorizontal,
                        new Vec3(0f, -(StepHeight + GroundProbeDistance), 0f), radius, height);
                    var dropAmount = steppedHorizontal.Y - dropped.Y;
                    var stepProgress = (dropped - position).Horizontal.Length;
                    var landedInsideStep = dropAmount <= StepHeight + MoveEpsilon;
                    if (landedInsideStep && stepProgress > flatProgress + MoveEpsilon)
                    {
                        finalPosition = dropped;
                    }
                }
            }

            // 再处理竖直移动：向下被阻挡视为落地，向上被阻挡则清零竖直速度。
            var verticalDelta = verticalVelocity * dt;
            var moved = world.Resolve(finalPosition, new Vec3(0f, verticalDelta, 0f), radius, height);
            var blockedDown = verticalDelta < 0f && moved.Y > finalPosition.Y + verticalDelta + MoveEpsilon;
            grounded = blockedDown || world.IsGrounded(moved, radius, height, GroundProbeDistance);
            if (grounded && verticalVelocity < 0f)
            {
                verticalVelocity = GameConstants.GroundStick;
            }
            else if (verticalDelta > 0f && moved.Y < finalPosition.Y + verticalDelta - MoveEpsilon)
            {
                verticalVelocity = 0f;
            }

            // 水平速度取实际位移速度，撞墙时受阻分量自然清零。
            var actualHorizontal = (moved - position).Horizontal;
            var resolvedHorizontal = dt > 0f ? actualHorizontal / dt : Vec3.Zero;
            newPosition = moved;
            newVelocity = new Vec3(resolvedHorizontal.X, verticalVelocity, resolvedHorizontal.Z);
        }

        // 把当前速度朝目标速度移动最多 maxDelta，用于加速与摩擦。
        private static Vec3 MoveTowards(Vec3 current, Vec3 target, float maxDelta)
        {
            var delta = target - current;
            var lengthSquared = delta.LengthSquared;
            if (lengthSquared <= maxDelta * maxDelta || lengthSquared <= 1e-12f)
            {
                return target;
            }

            var length = MathF.Sqrt(lengthSquared);
            return current + delta * (maxDelta / length);
        }
    }
}
