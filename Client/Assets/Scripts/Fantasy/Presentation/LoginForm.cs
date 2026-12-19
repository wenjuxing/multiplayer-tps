using System;
using FPSGame.Shared.Auth;
using UnityEngine;

namespace FPSGame.Client
{
    // 绘制轻度 IMGUI 登录表单，收集账号密码并显示登录状态与错误文案。
    public sealed class LoginForm
    {
        // 登录表单是否可见，登录成功后隐藏。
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

        // 缓存的标题、标签与提示文本样式，首次绘制时创建。
        private GUIStyle titleStyle;
        private GUIStyle labelStyle;
        private GUIStyle statusStyle;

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

        // 在 OnGUI 中绘制居中的登录表单，提交时回调规范化账号与密码。
        public void Draw(Action<string, string> onSubmit)
        {
            if (!Visible)
            {
                return;
            }

            // 首次绘制时创建缓存样式。
            if (titleStyle == null)
            {
                titleStyle = new GUIStyle(GUI.skin.label)
                {
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter
                };
                labelStyle = new GUIStyle(GUI.skin.label);
                statusStyle = new GUIStyle(GUI.skin.label)
                {
                    wordWrap = true
                };
            }

            // 按屏幕高度缩放字号与控件尺寸，保持不同分辨率下可读。
            var scale = Mathf.Max(1f, Screen.height / 1080f);
            var fontSize = Mathf.Max(14, Mathf.RoundToInt(22f * scale));
            titleStyle.fontSize = fontSize + 6;
            labelStyle.fontSize = fontSize;
            statusStyle.fontSize = fontSize;
            statusStyle.normal.textColor = statusIsError ? new Color(1f, 0.45f, 0.4f, 1f) : Color.white;

            var width = 420f * scale;
            var height = 320f * scale;
            var rect = new Rect((Screen.width - width) * 0.5f, (Screen.height - height) * 0.5f, width, height);
            var rowHeight = 36f * scale;
            var buttonHeight = 42f * scale;

            // 使用布局区域绘制标题、输入框、登录按钮与提示文本。
            GUILayout.BeginArea(rect, GUI.skin.box);
            GUILayout.Label("账号登录", titleStyle);
            GUILayout.Space(8f * scale);

            GUILayout.Label("账号", labelStyle);
            account = GUILayout.TextField(account, AccountRules.UsernameMaxLength, GUILayout.Height(rowHeight));

            GUILayout.Label("密码", labelStyle);
            password = GUILayout.PasswordField(password, '*', AccountRules.PasswordMaxLength, GUILayout.Height(rowHeight));
            GUILayout.Space(10f * scale);

            // 等待响应期间禁用按钮，避免重复提交。
            GUI.enabled = !submitting;
            if (GUILayout.Button(submitting ? "登录中…" : "登录", GUILayout.Height(buttonHeight)))
            {
                Submit(onSubmit);
            }
            GUI.enabled = true;

            if (!string.IsNullOrEmpty(status))
            {
                GUILayout.Space(8f * scale);
                GUILayout.Label(status, statusStyle);
            }
            GUILayout.EndArea();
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
