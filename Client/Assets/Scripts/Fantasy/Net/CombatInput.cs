using System;
using Fantasy;
using FPSGame.Shared.Simulation;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FPSGame.Client
{
    // 采集鼠标左键开火输入，向服务端发送 C2G_FireRequest 并按响应驱动开火与命中表现
    public sealed class CombatInput
    {
        // 射线起点相对胶囊中心的高度偏移，近似眼睛/胸口位置，单位为米
        private const float OriginHeightOffset = 0.5f;

        // 当前连接，用于取已登录 Session 发送开火请求
        private readonly FantasyConnection connection;

        // 本地预测对象，提供开火起点与朝向
        private readonly PredictedPlayer predicted;

        // 开火特效与占位音效
        private readonly ShotEffects shotEffects;

        // 准星命中标记
        private readonly HitMarkerUI hitMarkerUI;

        // 本地角色外观绑定器，提供武器枪口与开火动画
        private readonly HeroVisualBinder heroVisual;

        // 客户端开火序号，仅用于日志排查
        private uint clientTick;

        // 绑定连接、本地预测对象、表现层组件与本地角色外观
        public CombatInput(FantasyConnection connection, PredictedPlayer predicted, ShotEffects shotEffects, HitMarkerUI hitMarkerUI,
            HeroVisualBinder heroVisual)
        {
            this.connection = connection;
            this.predicted = predicted;
            this.shotEffects = shotEffects;
            this.hitMarkerUI = hitMarkerUI;
            this.heroVisual = heroVisual;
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

        // 用本地预测位置与水平朝向前方构造射线，异步等待服务端响应并播放命中反馈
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
                // 枪口火光从角色武器枪口位置播放，枪口不可用时回退到请求起点
                var muzzle = heroVisual != null ? heroVisual.Muzzle : null;
                var muzzlePosition = muzzle != null ? muzzle.position : new Vector3(origin.X, origin.Y, origin.Z);
                var shotDirection = new Vector3(direction.X, direction.Y, direction.Z);
                shotEffects?.PlayMuzzle(muzzlePosition, shotDirection);
                heroVisual?.PlayShoot();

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

                // 服务端拒绝时只打印错误码，不产生弹道、命中特效或命中标记
                if (response.ErrorCode != 0)
                {
                    Debug.Log($"[Combat] fire rejected error={response.ErrorCode}");
                    return;
                }

                // 弹道终点以服务端响应命中点为准，未命中时为服务端返回的射程终点
                var hitPoint = new Vec3(response.HitX, response.HitY, response.HitZ);
                shotEffects?.PlayTracer(muzzlePosition, new Vector3(response.HitX, response.HitY, response.HitZ));

                // 命中玩家、命中敌人与命中场景使用不同颜色与音效的反馈，未命中只有弹道线
                if (response.Hit == 1u)
                {
                    shotEffects?.PlayHit(hitPoint, true);
                    hitMarkerUI?.ShowHit(true);
                    Debug.Log($"[Combat] hit player target={response.TargetId} point=({response.HitX:0.###},{response.HitY:0.###},{response.HitZ:0.###})");
                }
                else if (response.Hit == 3u)
                {
                    shotEffects?.PlayHit(hitPoint, true);
                    hitMarkerUI?.ShowHit(true);
                    Debug.Log($"[Combat] hit enemy target={response.TargetId} point=({response.HitX:0.###},{response.HitY:0.###},{response.HitZ:0.###})");
                }
                else if (response.Hit == 2u)
                {
                    shotEffects?.PlayHit(hitPoint, false);
                    hitMarkerUI?.ShowHit(false);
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
