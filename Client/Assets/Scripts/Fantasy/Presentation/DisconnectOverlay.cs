using System;
using UnityEngine;

namespace FPSGame.Client
{
    // 绘制断线覆盖层，提供重连与返回登录两个操作并显示连接状态与错误文案。
    public sealed class DisconnectOverlay
    {
        // 面板基准尺寸，按 1080p 参考高度缩放，与登录面板保持同一视觉比例。
        private const float PanelWidth = 420f;
        private const float PanelHeight = 240f;
        private const float ReferenceHeight = 1080f;

        // 遮罩与控件配色，沿用登录面板的深色风格。
        private static readonly Color DimColor = new Color(0f, 0f, 0f, 0.6f);
        private static readonly Color PanelColor = new Color(0.08f, 0.09f, 0.12f, 0.94f);
        private static readonly Color PrimaryButtonColor = new Color(0.2f, 0.48f, 0.88f, 1f);
        private static readonly Color PrimaryButtonHoverColor = new Color(0.28f, 0.56f, 0.95f, 1f);
        private static readonly Color SecondaryButtonColor = new Color(0.28f, 0.3f, 0.36f, 1f);
        private static readonly Color SecondaryButtonHoverColor = new Color(0.36f, 0.38f, 0.45f, 1f);
        private static readonly Color StatusColor = new Color(0.9f, 0.75f, 0.45f, 1f);
        private static readonly Color ErrorColor = new Color(1f, 0.45f, 0.4f, 1f);

        // 断线覆盖层是否可见，断线时显示，重连成功或返回登录后隐藏。
        public bool Visible { get; private set; }

        // 是否正在等待重连结果，连接期间禁用按钮。
        private bool connecting;

        // 当前状态或错误提示文案。
        private string status = string.Empty;

        // 当前文案是否为错误提示，用于区分提示颜色。
        private bool statusIsError;

        // 缓存的标题、状态与按钮样式，首次绘制时创建。
        private GUIStyle titleStyle;
        private GUIStyle statusStyle;
        private GUIStyle buttonStyle;

        // 显示断线覆盖层并恢复可操作状态。
        public void Show()
        {
            Visible = true;
            connecting = false;
            status = "与服务器的连接已断开";
            statusIsError = false;
        }

        // 在覆盖层显示连接失败文案并恢复按钮。
        public void ShowError(string message)
        {
            connecting = false;
            status = string.IsNullOrEmpty(message) ? "连接失败" : message;
            statusIsError = true;
        }

        // 切换连接中状态，连接期间禁用按钮并显示重连中提示。
        public void SetConnecting(bool value)
        {
            connecting = value;
            if (value)
            {
                status = "重连中…";
                statusIsError = false;
            }
        }

        // 隐藏覆盖层并清空状态。
        public void Hide()
        {
            Visible = false;
            connecting = false;
            status = string.Empty;
            statusIsError = false;
        }

        // 在 OnGUI 中绘制遮罩、面板、状态文案与操作按钮。
        public void Draw(Action onReconnect, Action onReturnLogin)
        {
            if (!Visible)
            {
                return;
            }

            // 按屏幕高度缩放面板与字号，与其他界面保持一致。
            var scale = Mathf.Max(1f, Screen.height / ReferenceHeight);
            EnsureStyles(scale);

            // 全屏半透明遮罩压暗对局画面，断线期间不显示准星与 HUD。
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, DimColor, 0f, 0f);

            var panelWidth = PanelWidth * scale;
            var panelHeight = PanelHeight * scale;
            var panel = new Rect((Screen.width - panelWidth) * 0.5f, (Screen.height - panelHeight) * 0.5f, panelWidth, panelHeight);
            GUI.DrawTexture(panel, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, PanelColor, 0f, 0f);

            // 标题与状态/错误文案。
            GUI.Label(new Rect(panel.x + 20f * scale, panel.y + 24f * scale, panelWidth - 40f * scale, 40f * scale), "连接已断开", titleStyle);
            GUI.Label(new Rect(panel.x + 20f * scale, panel.y + 72f * scale, panelWidth - 40f * scale, 64f * scale), status, statusStyle);

            // 重连与返回登录按钮并排居中，连接期间禁用。
            var buttonWidth = 150f * scale;
            var buttonHeight = 44f * scale;
            var gap = 20f * scale;
            var buttonsY = panel.y + 160f * scale;
            var reconnectRect = new Rect(panel.x + (panelWidth - buttonWidth * 2f - gap) * 0.5f, buttonsY, buttonWidth, buttonHeight);
            var returnRect = new Rect(reconnectRect.x + buttonWidth + gap, buttonsY, buttonWidth, buttonHeight);

            var mousePosition = Event.current.mousePosition;
            GUI.enabled = !connecting;
            GUI.backgroundColor = connecting ? SecondaryButtonColor : (reconnectRect.Contains(mousePosition) ? PrimaryButtonHoverColor : PrimaryButtonColor);
            if (GUI.Button(reconnectRect, connecting ? "重连中…" : "重连", buttonStyle))
            {
                onReconnect?.Invoke();
            }

            GUI.backgroundColor = !connecting && returnRect.Contains(mousePosition) ? SecondaryButtonHoverColor : SecondaryButtonColor;
            if (GUI.Button(returnRect, "返回登录", buttonStyle))
            {
                onReturnLogin?.Invoke();
            }

            GUI.backgroundColor = Color.white;
            GUI.enabled = true;
        }

        // 首次绘制时创建缓存样式，并按缩放修正字号与文字颜色。
        private void EnsureStyles(float scale)
        {
            if (titleStyle == null)
            {
                titleStyle = new GUIStyle(GUI.skin.label)
                {
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter
                };
                statusStyle = new GUIStyle(GUI.skin.label)
                {
                    wordWrap = true,
                    alignment = TextAnchor.UpperCenter
                };

                // 按钮使用白色底图，绘制时通过 GUI.backgroundColor 着色。
                buttonStyle = new GUIStyle(GUI.skin.button)
                {
                    alignment = TextAnchor.MiddleCenter
                };
                buttonStyle.normal.background = Texture2D.whiteTexture;
                buttonStyle.hover.background = Texture2D.whiteTexture;
                buttonStyle.active.background = Texture2D.whiteTexture;
                buttonStyle.focused.background = Texture2D.whiteTexture;
                buttonStyle.normal.textColor = Color.white;
                buttonStyle.hover.textColor = Color.white;
                buttonStyle.active.textColor = Color.white;
                buttonStyle.focused.textColor = Color.white;
                buttonStyle.border = new RectOffset(0, 0, 0, 0);
            }

            titleStyle.fontSize = Mathf.Max(12, Mathf.RoundToInt(28f * scale));
            statusStyle.fontSize = Mathf.Max(12, Mathf.RoundToInt(18f * scale));
            buttonStyle.fontSize = Mathf.Max(12, Mathf.RoundToInt(20f * scale));
            statusStyle.normal.textColor = statusIsError ? ErrorColor : StatusColor;
        }
    }
}
