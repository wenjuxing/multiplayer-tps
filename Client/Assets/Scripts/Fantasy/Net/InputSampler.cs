using Fantasy;
using FPSGame.Shared;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FPSGame.Client
{
    // 按 30 Hz 采集 WASD 与左 Shift 奔跑输入，发送给服务端并驱动本地预测。
    public sealed class InputSampler
    {
        // 发送间隔，与服务端逻辑帧率一致。
        private static readonly float SendInterval = 1f / GameConstants.TickRate;

        // 单帧最多累计的时间，避免卡顿后补发大量过期输入。
        private const float MaxFrameDelta = 0.1f;

        // 朝向控制已移除，发送的水平视角固定为 0，与未旋转的相机朝向一致。
        private const float FixedYaw = 0f;

        // 朝向控制已移除，发送的垂直视角固定为 0。
        private const float FixedPitch = 0f;

        // 当前连接，用于取已登录 Session 发送输入。
        private readonly FantasyConnection connection;

        // 本地预测对象，每条输入生成后立即推进预测。
        private readonly PredictedPlayer predicted;

        // 输入发送时间累加器。
        private float accumulator;

        // 输入序号，每次发送自增。
        private uint inputTick;

        // 绑定连接与本地预测对象。
        public InputSampler(FantasyConnection connection, PredictedPlayer predicted)
        {
            this.connection = connection;
            this.predicted = predicted;
        }

        // 当前帧距下一次固定步进的时间比例，范围 0 到 1，供本地角色渲染插值使用。
        public float RenderAlpha => Mathf.Clamp01(accumulator / SendInterval);

        // 每帧调用：按累加时间每 1/30 秒采样发送一次输入。
        public void Update(float deltaTime)
        {
            // 未登录或连接断开时不采样也不发送。
            var session = connection != null ? connection.Session : null;
            if (session == null || session.IsDisposed)
            {
                return;
            }

            // 累加帧时间并在达到发送间隔时生成输入。
            accumulator += Mathf.Min(deltaTime, MaxFrameDelta);
            while (accumulator >= SendInterval)
            {
                accumulator -= SendInterval;
                SampleAndSend(session);
            }
        }

        // 采样 WASD 与左 Shift 状态，生成一条输入发送并交给本地预测。
        private void SampleAndSend(Session session)
        {
            var keyboard = Keyboard.current;
            var moveX = 0f;
            var moveZ = 0f;
            var run = false;

            // WASD 映射为世界右方向与前方向分量，左 Shift 为奔跑。
            if (keyboard != null)
            {
                if (keyboard.wKey.isPressed)
                {
                    moveZ += 1f;
                }

                if (keyboard.sKey.isPressed)
                {
                    moveZ -= 1f;
                }

                if (keyboard.dKey.isPressed)
                {
                    moveX += 1f;
                }

                if (keyboard.aKey.isPressed)
                {
                    moveX -= 1f;
                }

                run = keyboard.leftShiftKey.isPressed;
            }

            // 对角输入归一化，保证移动分量长度不超过 1。
            var lengthSquared = moveX * moveX + moveZ * moveZ;
            if (lengthSquared > 1f)
            {
                var scale = 1f / Mathf.Sqrt(lengthSquared);
                moveX *= scale;
                moveZ *= scale;
            }

            inputTick++;
            var buttons = run ? 1u : 0u;
            session.C2G_PlayerInput(inputTick, moveX, moveZ, FixedYaw, FixedPitch, buttons);

            // 同一条输入立即推进本地预测，不必等待服务端快照。
            if (predicted != null)
            {
                predicted.Step(inputTick, moveX, moveZ, FixedYaw, FixedPitch, run);
            }
        }
    }
}
