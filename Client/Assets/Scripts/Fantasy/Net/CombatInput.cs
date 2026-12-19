using System;
using Fantasy;
using FPSGame.Shared.Simulation;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FPSGame.Client
{
    // 采集鼠标左键开火输入，向服务端发送 C2G_FireRequest 并打印命中结果
    public sealed class CombatInput
    {
        // 射线起点相对胶囊中心的高度偏移，近似眼睛/胸口位置，单位为米
        private const float OriginHeightOffset = 0.5f;

        // 当前连接，用于取已登录 Session 发送开火请求
        private readonly FantasyConnection connection;

        // 本地预测对象，提供开火起点与朝向
        private readonly PredictedPlayer predicted;

        // 客户端开火序号，仅用于日志排查
        private uint clientTick;

        // 绑定连接与本地预测对象
        public CombatInput(FantasyConnection connection, PredictedPlayer predicted)
        {
            this.connection = connection;
            this.predicted = predicted;
        }

        // 每帧检测左键按下并发送一次开火请求
        public void Update()
        {
            // 未登录或连接断开时不发送开火请求
            var session = connection != null ? connection.Session : null;
            if (session == null || session.IsDisposed || predicted == null)
            {
                return;
            }

            var mouse = Mouse.current;
            if (mouse == null || !mouse.leftButton.wasPressedThisFrame)
            {
                return;
            }

            SendFire(session);
        }

        // 用本地预测位置与水平朝向前方构造射线，异步等待服务端响应并打印结果
        private async void SendFire(Session session)
        {
            try
            {
                // 起点取胶囊中心上方偏移，方向取当前水平朝向的正前方
                var origin = predicted.Position + Vec3.Up * OriginHeightOffset;
                var direction = Vec3.Normalize(PlayerMotor.ComputeWishDirection(predicted.Yaw, 0f, 1f));
                if (direction.LengthSquared <= 0f)
                {
                    direction = new Vec3(0f, 0f, 1f);
                }

                clientTick++;
                // 响应对象来自对象池，用完立即归还
                using var response = await session.C2G_FireRequest(
                    origin.X, origin.Y, origin.Z,
                    direction.X, direction.Y, direction.Z,
                    clientTick);

                // 等待期间可能已断线或重连，旧连接的响应直接忽略
                if (connection == null || connection.Session != session)
                {
                    return;
                }

                // 服务端拒绝时打印错误码，成功时按命中类型打印结果
                if (response.ErrorCode != 0)
                {
                    Debug.Log($"[Combat] fire rejected error={response.ErrorCode}");
                    return;
                }

                if (response.Hit == 1u)
                {
                    Debug.Log($"[Combat] hit player target={response.TargetId} point=({response.HitX:0.###},{response.HitY:0.###},{response.HitZ:0.###})");
                }
                else if (response.Hit == 2u)
                {
                    Debug.Log($"[Combat] hit scene point=({response.HitX:0.###},{response.HitY:0.###},{response.HitZ:0.###})");
                }
                else
                {
                    Debug.Log($"[Combat] miss point=({response.HitX:0.###},{response.HitY:0.###},{response.HitZ:0.###})");
                }
            }
            catch (Exception e)
            {
                // 请求超时或连接异常时打印原因，避免未处理异常
                Debug.LogWarning($"[Combat] fire failed: {e.Message}");
            }
        }
    }
}
