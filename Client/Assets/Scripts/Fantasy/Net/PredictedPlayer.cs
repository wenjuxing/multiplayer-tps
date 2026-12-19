using System;
using System.Collections.Generic;
using FPSGame.Shared;
using FPSGame.Shared.Config;
using FPSGame.Shared.Simulation;

namespace FPSGame.Client
{
    // 维护本地玩家的预测状态、未确认输入队列与快照回滚重放。
    public sealed class PredictedPlayer
    {
        // 固定预测步长，与服务端逻辑步长一致。
        private static readonly float StepSeconds = 1f / GameConstants.TickRate;

        // 共享碰撞世界，与服务端使用同一份关卡数据。
        private readonly CollisionWorld world;

        // 已发送但尚未被快照确认的输入队列，按发送顺序排列。
        private readonly List<PendingInput> pendingInputs = new List<PendingInput>();

        // 预测的胶囊中心位置。
        private Vec3 position;

        // 上一次固定预测步进前的胶囊中心位置，用于本地渲染插值。
        private Vec3 previousPosition;

        // 预测的世界空间速度。
        private Vec3 velocity;

        // 最近一次输入对应的水平视角弧度。
        private float yaw;

        // 上一次固定预测步进前的水平视角弧度，用于本地渲染插值。
        private float previousYaw;

        // 最近一次输入对应的垂直视角弧度。
        private float pitch;

        // 本地玩家编号，用于在快照中查找自己。
        public long PlayerId { get; private set; }

        // 当前预测位置。
        public Vec3 Position => position;

        // 当前预测速度。
        public Vec3 Velocity => velocity;

        // 当前水平视角弧度。
        public float Yaw => yaw;

        // 当前垂直视角弧度。
        public float Pitch => pitch;

        // 最近一次快照中本地玩家是否存活，用于死亡期间暂停输入与预测。
        public bool IsAlive { get; private set; } = true;

        // 最近一次快照中本地玩家的血量，仅用于表现层显示。
        public float Health { get; private set; } = HeroConfig.Default.MaxHealth;

        // 是否已收到至少一帧包含本地玩家的快照。
        public bool HasSnapshot { get; private set; }

        // 使用共享碰撞世界创建预测状态，初始位置为关卡出生点。
        public PredictedPlayer(CollisionWorld world)
        {
            this.world = world;
            position = world.Spawn;
            previousPosition = position;
            velocity = Vec3.Zero;
        }

        // 设置登录返回的本地玩家编号。
        public void SetPlayerId(long playerId)
        {
            PlayerId = playerId;
        }

        // 记录一条新输入并立即用共享移动规则推进本地预测。
        public void Step(uint inputTick, float moveX, float moveZ, float inputYaw, float inputPitch, bool run)
        {
            var input = new PendingInput
            {
                InputTick = inputTick,
                MoveX = moveX,
                MoveZ = moveZ,
                Yaw = inputYaw,
                Pitch = inputPitch,
                Run = run
            };
            pendingInputs.Add(input);

            // 记录本次固定步进前的状态，供表现层在相邻预测步之间插值显示。
            previousPosition = position;
            previousYaw = yaw;
            Simulate(input);
        }

        // 收到快照后丢弃已确认输入，回到服务端状态并重放剩余未确认输入。
        public void ApplySnapshot(SnapshotFrame frame)
        {
            if (frame == null || PlayerId <= 0)
            {
                return;
            }

            if (!SnapshotBuffer.TryFindPlayer(frame, PlayerId, out var remote))
            {
                return;
            }

            // 记录快照中的存活与血量状态，供输入门控与 HUD 显示使用。
            var hadSnapshot = HasSnapshot;
            var wasAlive = IsAlive;
            IsAlive = remote.Alive;
            Health = remote.Health;
            HasSnapshot = true;

            // 死亡快照：服务端停止确认输入，清空未确认队列并直接对齐到权威状态，不重放任何输入。
            if (!remote.Alive)
            {
                pendingInputs.Clear();
                position = new Vec3(remote.X, remote.Y, remote.Z);
                velocity = new Vec3(remote.VX, remote.VY, remote.VZ);
                yaw = remote.Yaw;
                // 死亡与复活位置可能相距较远，重置插值起点避免外观从死亡点滑向复活点。
                previousPosition = position;
                previousYaw = yaw;
                return;
            }

            // 已按序号发送的输入连续排列，从队首移除所有不大于确认序号的项。
            var confirmedCount = 0;
            while (confirmedCount < pendingInputs.Count && pendingInputs[confirmedCount].InputTick <= frame.LastAckInput)
            {
                confirmedCount++;
            }

            if (confirmedCount > 0)
            {
                pendingInputs.RemoveRange(0, confirmedCount);
            }

            // 重置为服务端快照中的权威位置、速度与朝向。
            position = new Vec3(remote.X, remote.Y, remote.Z);
            velocity = new Vec3(remote.VX, remote.VY, remote.VZ);
            yaw = remote.Yaw;

            // 按原顺序重放尚未确认的输入，不重复入队也不重复发送。
            for (var index = 0; index < pendingInputs.Count; index++)
            {
                Simulate(pendingInputs[index]);
            }

            // 首次快照或复活后位置发生跳变，重置插值起点，避免从旧位置滑向新位置。
            if (!hadSnapshot || !wasAlive)
            {
                previousPosition = position;
                previousYaw = yaw;
            }
        }

        // 按 0 到 1 的渲染比例在上一次固定预测步与当前预测位置之间插值，供本地角色平滑显示。
        public Vec3 SampleRenderPosition(float alpha)
        {
            var t = Clamp01(alpha);
            return Vec3.Lerp(previousPosition, position, t);
        }

        // 按 0 到 1 的渲染比例在上一次与当前水平朝向之间按最短角插值。
        public float SampleRenderYaw(float alpha)
        {
            var t = Clamp01(alpha);
            var delta = yaw - previousYaw;
            delta -= 2f * MathF.PI * MathF.Round(delta / (2f * MathF.PI));
            return previousYaw + delta * t;
        }

        // 清空预测状态与未确认输入，断线时调用。
        public void Reset()
        {
            pendingInputs.Clear();
            position = world.Spawn;
            previousPosition = position;
            velocity = Vec3.Zero;
            yaw = 0f;
            previousYaw = 0f;
            pitch = 0f;
            IsAlive = true;
            Health = HeroConfig.Default.MaxHealth;
            HasSnapshot = false;
        }

        // 使用共享移动规则以固定步长推进一条输入。
        private void Simulate(PendingInput input)
        {
            var wishDirection = PlayerMotor.ComputeWishDirection(input.Yaw, input.MoveX, input.MoveZ);
            PlayerMotor.Step(position, velocity, StepSeconds, wishDirection, input.Run, world,
                out var newPosition, out var newVelocity, out _);
            position = newPosition;
            velocity = newVelocity;
            yaw = input.Yaw;
            pitch = input.Pitch;
        }

        // 把渲染插值比例限制在 0 到 1 之间。
        private static float Clamp01(float value)
        {
            if (value <= 0f)
            {
                return 0f;
            }

            if (value >= 1f)
            {
                return 1f;
            }

            return value;
        }

        // 保存一条已发送未确认的输入。
        private struct PendingInput
        {
            // 输入序号。
            public uint InputTick;

            // 相机右方向移动分量。
            public float MoveX;

            // 相机前方向移动分量。
            public float MoveZ;

            // 水平视角弧度。
            public float Yaw;

            // 垂直视角弧度。
            public float Pitch;

            // 是否奔跑。
            public bool Run;
        }
    }
}
