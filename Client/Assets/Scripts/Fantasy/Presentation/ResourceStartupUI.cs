// 在登录前绘制资源初始化、更新下载和失败重试界面。
using System;
using UnityEngine;

namespace FPSGame.Client
{
    // 资源启动界面只读取 ClientResourceService 对外状态，不直接调用 YooAsset。
    public sealed class ResourceStartupUI
    {
        // 面板参考尺寸，按屏幕高度缩放并在窄屏上收缩。
        private const float PanelWidth = 520f;
        private const float PanelHeight = 220f;
        private const float ReferenceHeight = 1080f;

        // 背景、面板、进度条与文字颜色，保持与登录和断线界面一致。
        private static readonly Color OverlayColor = new Color(0.03f, 0.04f, 0.06f, 0.82f);
        private static readonly Color PanelColor = new Color(0.08f, 0.09f, 0.12f, 0.96f);
        private static readonly Color ProgressBackColor = new Color(0.2f, 0.22f, 0.27f, 1f);
        private static readonly Color ProgressColor = new Color(0.2f, 0.48f, 0.88f, 1f);
        private static readonly Color LabelColor = new Color(0.86f, 0.88f, 0.92f, 1f);
        private static readonly Color ErrorColor = new Color(1f, 0.45f, 0.4f, 1f);
        private static readonly Color ButtonColor = new Color(0.2f, 0.48f, 0.88f, 1f);

        // 是否已经点击重试，防止异步操作启动前重复提交。
        private bool retryRequested;

        // 缓存的标题、正文、错误和按钮样式。
        private GUIStyle titleStyle;
        private GUIStyle bodyStyle;
        private GUIStyle errorStyle;
        private GUIStyle buttonStyle;

        // 清除上一次重试锁定状态，重新开始启动流程时调用。
        public void Reset()
        {
            retryRequested = false;
        }

        // 根据资源服务当前阶段绘制启动面板，失败时提供重试入口。
        public void Draw(ClientResourceService service, Action retry)
        {
            if (service == null || service.Stage == ClientResourceStage.NotStarted ||
                service.Stage == ClientResourceStage.Ready)
            {
                return;
            }

            if (service.Stage != ClientResourceStage.Failed)
            {
                retryRequested = false;
            }

            float scale = Mathf.Max(1f, Screen.height / ReferenceHeight);
            EnsureStyles(scale);

            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height),
                Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, OverlayColor, 0f, 0f);

            float width = Mathf.Min(PanelWidth * scale, Screen.width - 32f);
            float height = Mathf.Min(PanelHeight * scale, Screen.height - 32f);
            Rect panel = new Rect((Screen.width - width) * 0.5f, (Screen.height - height) * 0.5f, width, height);
            GUI.DrawTexture(panel, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, PanelColor, 0f, 0f);

            float margin = Mathf.Min(26f * scale, width * 0.08f);
            Rect titleRect = new Rect(panel.x + margin, panel.y + 20f * scale, width - margin * 2f, 42f * scale);
            GUI.Label(titleRect, "资源准备", titleStyle);

            Rect bodyRect = new Rect(panel.x + margin, panel.y + 68f * scale, width - margin * 2f, 62f * scale);
            GUI.Label(bodyRect, GetStageText(service), service.Stage == ClientResourceStage.Failed ? errorStyle : bodyStyle);

            if (service.Stage == ClientResourceStage.Downloading)
            {
                DrawProgress(panel, margin, scale, service.Progress);
            }

            if (service.Stage == ClientResourceStage.Failed)
            {
                DrawRetryButton(panel, margin, scale, retry);
            }
        }

        // 返回当前资源阶段的用户可读说明。
        private static string GetStageText(ClientResourceService service)
        {
            switch (service.Stage)
            {
                case ClientResourceStage.InitializingPackage:
                    return "正在初始化资源系统…";
                case ClientResourceStage.RequestingVersion:
                    return "正在检查资源版本…";
                case ClientResourceStage.LoadingManifest:
                    return "正在加载资源清单…";
                case ClientResourceStage.Downloading:
                    if (service.TotalDownloadBytes <= 0)
                    {
                        return "正在下载资源…";
                    }

                    return $"正在下载资源  {service.CurrentDownloadBytes}/{service.TotalDownloadBytes} 字节";
                case ClientResourceStage.Failed:
                    return string.IsNullOrEmpty(service.LastError) ? "资源准备失败，请重试" : service.LastError;
                default:
                    return "正在准备资源…";
            }
        }

        // 绘制下载进度条和当前完成比例。
        private void DrawProgress(Rect panel, float margin, float scale, float progress)
        {
            float barWidth = panel.width - margin * 2f;
            float barHeight = 18f * scale;
            Rect background = new Rect(panel.x + margin, panel.y + 144f * scale, barWidth, barHeight);
            GUI.DrawTexture(background, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f,
                ProgressBackColor, 0f, 0f);

            float clamped = Mathf.Clamp01(progress);
            if (clamped > 0f)
            {
                Rect foreground = new Rect(background.x, background.y, background.width * clamped, background.height);
                GUI.DrawTexture(foreground, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f,
                    ProgressColor, 0f, 0f);
            }
        }

        // 绘制错误阶段的重试按钮，重试启动后禁用重复点击。
        private void DrawRetryButton(Rect panel, float margin, float scale, Action retry)
        {
            float buttonWidth = Mathf.Min(170f * scale, panel.width - margin * 2f);
            float buttonHeight = 44f * scale;
            Rect buttonRect = new Rect(panel.x + (panel.width - buttonWidth) * 0.5f,
                panel.y + panel.height - buttonHeight - 22f * scale, buttonWidth, buttonHeight);

            GUI.enabled = !retryRequested;
            GUI.backgroundColor = retryRequested ? Color.gray : ButtonColor;
            if (GUI.Button(buttonRect, retryRequested ? "正在重试…" : "重试", buttonStyle))
            {
                retryRequested = true;
                retry?.Invoke();
            }
            GUI.backgroundColor = Color.white;
            GUI.enabled = true;
        }

        // 首次绘制时创建缓存样式，并按屏幕比例调整字号。
        private void EnsureStyles(float scale)
        {
            if (titleStyle == null)
            {
                titleStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Bold,
                    normal = { textColor = LabelColor }
                };
                bodyStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    wordWrap = true,
                    normal = { textColor = LabelColor }
                };
                errorStyle = new GUIStyle(bodyStyle)
                {
                    normal = { textColor = ErrorColor }
                };
                buttonStyle = new GUIStyle(GUI.skin.button)
                {
                    alignment = TextAnchor.MiddleCenter,
                    normal = { textColor = Color.white },
                    hover = { textColor = Color.white },
                    active = { textColor = Color.white },
                    focused = { textColor = Color.white }
                };
            }

            titleStyle.fontSize = Mathf.Max(18, Mathf.RoundToInt(28f * scale));
            bodyStyle.fontSize = Mathf.Max(14, Mathf.RoundToInt(19f * scale));
            errorStyle.fontSize = Mathf.Max(14, Mathf.RoundToInt(18f * scale));
            buttonStyle.fontSize = Mathf.Max(14, Mathf.RoundToInt(20f * scale));
        }
    }
}
