using UnityEngine;

namespace FPSGame.Client
{
    // 在屏幕左上角显示本地玩家的快照血量与死亡复活倒计时，不修改任何权威状态。
    public sealed class HealthHUD
    {
        // 服务端死亡到复活的等待时间，单位为秒，与 WorldSimulation.RespawnDelaySeconds 保持一致。
        private const float RespawnSeconds = 3f;

        // HUD 是否可见，尚未收到本地快照或清理后隐藏。
        private bool visible;

        // 当前显示的快照血量。
        private float health;

        // 当前是否处于死亡倒计时状态。
        private bool dead;

        // 首次观察到死亡状态的本地时间，用于计算复活倒计时。
        private double deathObservedTime;

        // 当前死亡倒计时剩余时间，单位为秒。
        private float remainingSeconds;

        // 缓存的 HUD 文本样式，首次绘制时创建。
        private GUIStyle labelStyle;

        // 从本地预测状态读取快照血量与存活状态，并按本地时间更新死亡倒计时。
        public void Update(PredictedPlayer predicted, double now)
        {
            // 尚未收到包含本地玩家的快照时隐藏 HUD。
            if (predicted == null || !predicted.HasSnapshot)
            {
                visible = false;
                dead = false;
                remainingSeconds = 0f;
                return;
            }

            visible = true;
            health = predicted.Health;

            // 存活时清除死亡计时并恢复血量显示。
            if (predicted.IsAlive)
            {
                dead = false;
                deathObservedTime = 0.0;
                remainingSeconds = 0f;
                return;
            }

            // 首次观察到死亡时记录起始时间，倒计时从该时刻起按服务端复活时长递减。
            if (!dead)
            {
                dead = true;
                deathObservedTime = now;
            }

            var elapsed = now - deathObservedTime;
            remainingSeconds = Mathf.Max(0f, RespawnSeconds - (float)elapsed);
        }

        // 隐藏 HUD 并清除倒计时状态，断线或世界清理时调用。
        public void Reset()
        {
            visible = false;
            dead = false;
            health = 0f;
            deathObservedTime = 0.0;
            remainingSeconds = 0f;
        }

        // 在 OnGUI 中绘制血量或死亡倒计时文本，非可见或非重绘事件直接跳过。
        public void Draw()
        {
            // 只在 IMGUI 重绘阶段绘制，避免布局阶段产生无效绘制。
            if (!visible || Event.current == null || Event.current.type != EventType.Repaint)
            {
                return;
            }

            // 首次绘制时按当前皮肤创建缓存样式，字号随屏幕高度缩放。
            if (labelStyle == null)
            {
                labelStyle = new GUIStyle(GUI.skin.label);
                labelStyle.fontStyle = FontStyle.Bold;
                labelStyle.alignment = TextAnchor.UpperLeft;
            }

            var scale = Mathf.Max(1f, Screen.height / 1080f);
            labelStyle.fontSize = Mathf.Max(14, Mathf.RoundToInt(28f * scale));

            // 存活显示快照血量，死亡显示倒计时，两者使用不同颜色便于区分。
            string text;
            if (dead)
            {
                labelStyle.normal.textColor = new Color(1f, 0.82f, 0.25f, 1f);
                text = $"RESPAWN IN {remainingSeconds:0.0}s";
            }
            else
            {
                labelStyle.normal.textColor = Color.white;
                text = $"HP {health:0}";
            }

            var margin = 16f * scale;
            var rect = new Rect(margin, margin, Screen.width * 0.5f, labelStyle.fontSize * 1.6f);
            GUI.Label(rect, text, labelStyle);
        }
    }
}
