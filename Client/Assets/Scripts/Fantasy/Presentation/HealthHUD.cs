using UnityEngine;

namespace FPSGame.Client
{
    // 显示本地玩家的快照血量，阵亡时在屏幕中央显示阵亡与复活倒计时提示，不修改任何权威状态。
    public sealed class HealthHUD
    {
        // 服务端死亡到复活的等待时间，单位为秒，与 WorldSimulation.RespawnDelaySeconds 保持一致。
        private const float RespawnSeconds = 3f;

        // 阵亡提示面板的深色半透明底色，与登录面板风格一致。
        private static readonly Color DeathPanelColor = new Color(0.08f, 0.09f, 0.12f, 0.85f);

        // 阵亡标题颜色。
        private static readonly Color DeathTitleColor = new Color(1f, 0.45f, 0.4f, 1f);

        // 复活倒计时颜色。
        private static readonly Color CountdownColor = new Color(0.9f, 0.75f, 0.45f, 1f);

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
        private GUIStyle deathTitleStyle;
        private GUIStyle countdownStyle;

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

        // 在 OnGUI 中绘制血量或阵亡提示，非可见或非重绘事件直接跳过。
        public void Draw()
        {
            // 只在 IMGUI 重绘阶段绘制，避免布局阶段产生无效绘制。
            if (!visible || Event.current == null || Event.current.type != EventType.Repaint)
            {
                return;
            }

            EnsureStyles();
            var scale = Mathf.Max(1f, Screen.height / 1080f);
            labelStyle.fontSize = Mathf.Max(14, Mathf.RoundToInt(28f * scale));
            deathTitleStyle.fontSize = Mathf.Max(14, Mathf.RoundToInt(32f * scale));
            countdownStyle.fontSize = Mathf.Max(12, Mathf.RoundToInt(20f * scale));

            // 存活显示左上角血量，阵亡显示屏幕中央的阵亡与复活倒计时提示。
            if (dead)
            {
                DrawDeathPrompt(scale);
            }
            else
            {
                var margin = 16f * scale;
                var rect = new Rect(margin, margin, Screen.width * 0.5f, labelStyle.fontSize * 1.6f);
                GUI.Label(rect, $"HP {health:0}", labelStyle);
            }
        }

        // 首次绘制时创建缓存样式。
        private void EnsureStyles()
        {
            if (labelStyle != null)
            {
                return;
            }

            labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.UpperLeft,
                normal = { textColor = Color.white }
            };
            deathTitleStyle = new GUIStyle(GUI.skin.label)
            {
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = DeathTitleColor }
            };
            countdownStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = CountdownColor }
            };
        }

        // 在屏幕中央绘制阵亡面板、标题与复活倒计时。
        private void DrawDeathPrompt(float scale)
        {
            var panelWidth = 360f * scale;
            var panelHeight = 140f * scale;
            var panel = new Rect((Screen.width - panelWidth) * 0.5f, (Screen.height - panelHeight) * 0.5f, panelWidth, panelHeight);
            GUI.DrawTexture(panel, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, DeathPanelColor, 0f, 0f);
            GUI.Label(new Rect(panel.x, panel.y + 24f * scale, panelWidth, 44f * scale), "已阵亡", deathTitleStyle);
            GUI.Label(new Rect(panel.x, panel.y + 76f * scale, panelWidth, 36f * scale), $"{remainingSeconds:0.0} 秒后复活", countdownStyle);
        }
    }
}
