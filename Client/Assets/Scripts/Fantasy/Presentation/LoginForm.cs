using System;
using FPSGame.Shared.Auth;
using UnityEngine;

namespace FPSGame.Client
{
    // 绘制与现有登录界面视觉一致的 IMGUI 登录表单，收集用户名密码并显示状态与错误文案。
    public sealed class LoginForm
    {
        // 面板基准尺寸，按 1080p 参考高度缩放，与现有 TestScene 登录面板一致。
        private const float PanelWidth = 420f;
        private const float PanelHeight = 400f;
        private const float ReferenceHeight = 1080f;

        // 输入框占位提示，与现有登录面板一致。
        private const string UsernamePlaceholder = "3–32 位字母、数字或下划线";
        private const string PasswordPlaceholder = "8–64 位";

        // 面板与控件配色，沿用现有登录面板的深色面板、浅灰标签、蓝色按钮与金色状态文案。
        private static readonly Color PanelColor = new Color(0.08f, 0.09f, 0.12f, 0.94f);
        private static readonly Color LabelColor = new Color(0.8f, 0.82f, 0.86f, 1f);
        private static readonly Color InputTextColor = new Color(0.1f, 0.1f, 0.1f, 1f);
        private static readonly Color PlaceholderColor = new Color(0.45f, 0.45f, 0.45f, 1f);
        private static readonly Color ButtonColor = new Color(0.2f, 0.48f, 0.88f, 1f);
        private static readonly Color ButtonHoverColor = new Color(0.28f, 0.56f, 0.95f, 1f);
        private static readonly Color ButtonDisabledColor = new Color(0.28f, 0.3f, 0.36f, 1f);
        private static readonly Color StatusColor = new Color(0.9f, 0.75f, 0.45f, 1f);
        private static readonly Color ErrorColor = new Color(1f, 0.45f, 0.4f, 1f);

        // 登录表单是否可见，登录成功后隐藏，返回登录时通过 Show 重新显示。
        public bool Visible { get; private set; } = true;

        // 是否正在等待服务端登录响应。
        private bool submitting;

        // 账号输入框内容。
        private string account = string.Empty;

        // 密码输入框内容。
        private string password = string.Empty;

        // 当前状态或错误提示文案。
        private string status = string.Empty;

        // 当前文案是否为错误提示，用于区分提示颜色。
        private bool statusIsError;

        // 缓存的标题、标签、输入框、按钮与提示文本样式，首次绘制时创建。
        private GUIStyle titleStyle;
        private GUIStyle labelStyle;
        private GUIStyle inputStyle;
        private GUIStyle buttonStyle;
        private GUIStyle statusStyle;
        private GUIStyle placeholderStyle;

        // 显示登录失败文案并恢复可重试状态，保留账号并清空密码。
        public void ShowError(string message)
        {
            submitting = false;
            password = string.Empty;
            status = string.IsNullOrEmpty(message) ? "登录失败" : message;
            statusIsError = true;
        }

        // 隐藏登录表单并清空密码与提示。
        public void Hide()
        {
            Visible = false;
            submitting = false;
            password = string.Empty;
            status = string.Empty;
            statusIsError = false;
        }

        // 重新显示登录表单，保留传入账号并清空密码与提示，用于断线后返回登录。
        public void Show(string accountPreset)
        {
            Visible = true;
            submitting = false;
            account = accountPreset ?? string.Empty;
            password = string.Empty;
            status = string.Empty;
            statusIsError = false;
        }

        // 在 OnGUI 中绘制居中的登录面板，提交时回调规范化账号与密码。
        public void Draw(Action<string, string> onSubmit)
        {
            if (!Visible)
            {
                return;
            }

            // 按屏幕高度缩放字号与面板尺寸，保持不同分辨率下与现有登录面板比例一致。
            var scale = Mathf.Max(1f, Screen.height / ReferenceHeight);
            EnsureStyles(scale);

            // 面板居中显示，控件采用与现有登录面板一致的顶部偏移与内容宽度。
            var panelWidth = PanelWidth * scale;
            var panelHeight = PanelHeight * scale;
            var panel = new Rect((Screen.width - panelWidth) * 0.5f, (Screen.height - panelHeight) * 0.5f, panelWidth, panelHeight);
            GUI.DrawTexture(panel, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, PanelColor, 0f, 0f);

            // 内容区宽 340，水平居中于面板。
            var contentWidth = 340f * scale;
            var contentX = panel.x + (panelWidth - contentWidth) * 0.5f;

            // 标题。
            GUI.Label(new Rect(panel.x + 20f * scale, panel.y + 24f * scale, 380f * scale, 40f * scale), "账号登录", titleStyle);

            // 用户名标签、输入框与占位提示。
            GUI.Label(new Rect(contentX, panel.y + 84f * scale, contentWidth, 24f * scale), "用户名", labelStyle);
            var usernameRect = new Rect(contentX, panel.y + 112f * scale, contentWidth, 40f * scale);
            account = GUI.TextField(usernameRect, account, AccountRules.UsernameMaxLength, inputStyle);
            if (string.IsNullOrEmpty(account))
            {
                DrawPlaceholder(usernameRect, UsernamePlaceholder, scale);
            }

            // 密码标签、输入框与占位提示。
            GUI.Label(new Rect(contentX, panel.y + 166f * scale, contentWidth, 24f * scale), "密码", labelStyle);
            var passwordRect = new Rect(contentX, panel.y + 194f * scale, contentWidth, 40f * scale);
            password = GUI.PasswordField(passwordRect, password, '*', AccountRules.PasswordMaxLength, inputStyle);
            if (string.IsNullOrEmpty(password))
            {
                DrawPlaceholder(passwordRect, PasswordPlaceholder, scale);
            }

            // 登录按钮居中显示，等待响应期间禁用并切换为灰色。
            var buttonWidth = 150f * scale;
            var buttonHeight = 44f * scale;
            var buttonRect = new Rect(panel.x + (panelWidth - buttonWidth) * 0.5f, panel.y + 262f * scale, buttonWidth, buttonHeight);
            var hovered = buttonRect.Contains(Event.current.mousePosition);
            GUI.enabled = !submitting;
            GUI.backgroundColor = submitting ? ButtonDisabledColor : (hovered ? ButtonHoverColor : ButtonColor);
            if (GUI.Button(buttonRect, submitting ? "登录中…" : "登录", buttonStyle))
            {
                Submit(onSubmit);
            }
            GUI.backgroundColor = Color.white;
            GUI.enabled = true;

            // 状态与错误文案显示在面板底部。
            if (!string.IsNullOrEmpty(status))
            {
                GUI.Label(new Rect(panel.x + 20f * scale, panel.y + 322f * scale, 380f * scale, 56f * scale), status, statusStyle);
            }
        }

        // 首次绘制时创建缓存样式，并按缩放修正字号、内边距与文字颜色。
        private void EnsureStyles(float scale)
        {
            if (titleStyle == null)
            {
                titleStyle = new GUIStyle(GUI.skin.label)
                {
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter
                };
                labelStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleLeft
                };

                // 输入框使用白色背景与深色文字，复刻现有登录面板的浅色输入框。
                inputStyle = new GUIStyle(GUI.skin.textField)
                {
                    alignment = TextAnchor.MiddleLeft
                };
                inputStyle.normal.background = Texture2D.whiteTexture;
                inputStyle.hover.background = Texture2D.whiteTexture;
                inputStyle.focused.background = Texture2D.whiteTexture;
                inputStyle.active.background = Texture2D.whiteTexture;
                inputStyle.normal.textColor = InputTextColor;
                inputStyle.hover.textColor = InputTextColor;
                inputStyle.focused.textColor = InputTextColor;
                inputStyle.active.textColor = InputTextColor;
                inputStyle.border = new RectOffset(0, 0, 0, 0);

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

                statusStyle = new GUIStyle(GUI.skin.label)
                {
                    wordWrap = true,
                    alignment = TextAnchor.UpperCenter
                };
                placeholderStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleLeft
                };
            }

            titleStyle.fontSize = ScaleFont(28, scale);
            labelStyle.fontSize = ScaleFont(20, scale);
            inputStyle.fontSize = ScaleFont(20, scale);
            buttonStyle.fontSize = ScaleFont(20, scale);
            statusStyle.fontSize = ScaleFont(18, scale);
            placeholderStyle.fontSize = ScaleFont(18, scale);
            labelStyle.normal.textColor = LabelColor;
            statusStyle.normal.textColor = statusIsError ? ErrorColor : StatusColor;
            placeholderStyle.normal.textColor = PlaceholderColor;

            var horizontal = Mathf.RoundToInt(10f * scale);
            var vertical = Mathf.RoundToInt(8f * scale);
            inputStyle.padding = new RectOffset(horizontal, horizontal, vertical, vertical);
        }

        // 在输入框内左侧绘制占位提示，输入为空时可见。
        private void DrawPlaceholder(Rect fieldRect, string text, float scale)
        {
            var padding = 10f * scale;
            GUI.Label(new Rect(fieldRect.x + padding, fieldRect.y, fieldRect.width - padding * 2f, fieldRect.height), text, placeholderStyle);
        }

        // 把参考字号按屏幕高度缩放，并限制最小可读字号。
        private static int ScaleFont(int referenceSize, float scale)
        {
            return Mathf.Max(12, Mathf.RoundToInt(referenceSize * scale));
        }

        // 本地校验输入后进入提交中状态并回调登录。
        private void Submit(Action<string, string> onSubmit)
        {
            if (submitting)
            {
                return;
            }

            // 先在本地校验格式，与服务端使用同一套共享规则。
            var normalized = AccountRules.NormalizeUsername(account);
            if (!AccountRules.IsValidUsername(normalized) || !AccountRules.IsValidPassword(password))
            {
                status = "用户名或密码格式不正确";
                statusIsError = true;
                return;
            }

            // 校验通过后进入等待响应状态，由外部完成连接与登录。
            submitting = true;
            status = "登录中…";
            statusIsError = false;
            onSubmit?.Invoke(normalized, password);
        }
    }
}
