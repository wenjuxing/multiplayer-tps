using UnityEngine;

namespace FPSGame.Client
{
    // 绘制屏幕准星与命中标记，按命中类型区分颜色并控制命中标记显示 100 毫秒。
    public sealed class HitMarkerUI
    {
        // 命中标记的显示时间，单位为秒。
        private const float HitMarkerSeconds = 0.1f;

        // 命中玩家时准星标记的颜色，与场景命中颜色区分。
        private static readonly Color PlayerHitColor = new Color(1f, 0.25f, 0.2f, 1f);

        // 命中场景时准星标记的颜色。
        private static readonly Color SceneHitColor = new Color(1f, 0.82f, 0.25f, 1f);

        // 准星线条颜色。
        private static readonly Color CrosshairColor = new Color(1f, 1f, 1f, 0.9f);

        // 命中标记剩余显示时间，单位为秒，为 0 时不显示标记。
        private float remainingSeconds;

        // 当前命中标记使用的颜色。
        private Color markerColor = PlayerHitColor;

        // 收到服务端命中响应后显示命中标记并重新计时 100 毫秒。
        public void ShowHit(bool playerHit)
        {
            remainingSeconds = HitMarkerSeconds;
            markerColor = playerHit ? PlayerHitColor : SceneHitColor;
        }

        // 每帧递减命中标记计时，归零后隐藏。
        public void Update(float deltaTime)
        {
            if (remainingSeconds <= 0f)
            {
                return;
            }

            remainingSeconds -= deltaTime;
            if (remainingSeconds < 0f)
            {
                remainingSeconds = 0f;
            }
        }

        // 清除命中标记计时与颜色，断线或世界清理时调用。
        public void Reset()
        {
            remainingSeconds = 0f;
            markerColor = PlayerHitColor;
        }

        // 在 OnGUI 中绘制准星与命中标记，非存活状态或非重绘事件直接跳过。
        public void Draw(bool localAlive)
        {
            // 只在 IMGUI 重绘阶段绘制，避免布局阶段产生无效绘制。
            if (!localAlive || Event.current == null || Event.current.type != EventType.Repaint)
            {
                return;
            }

            var center = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);

            // 屏幕尺寸变化时按高度比例缩放准星与命中标记，保证不同分辨率下可见。
            var scale = Mathf.Max(1f, Screen.height / 1080f);
            var thickness = Mathf.Max(1f, 2f * scale);
            var gap = 6f * scale;
            var length = 14f * scale;

            // 在准星标记下方先绘制白色十字准星，四段相对于屏幕中心对称。
            DrawCrosshair(center, gap, length, thickness);

            // 仅计时大于 0 时绘制命中标记，颜色区分玩家命中与场景命中。
            if (remainingSeconds > 0f)
            {
                DrawHitMarker(center, gap, length, Mathf.Max(2f, 3f * scale));
            }
        }

        // 绘制位于屏幕中心的十字准星。
        private void DrawCrosshair(Vector2 center, float gap, float length, float thickness)
        {
            var halfThickness = thickness * 0.5f;

            // 左、右两段水平短线。
            GUI.DrawTexture(new Rect(center.x - gap - length, center.y - halfThickness, length, thickness),
                Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, CrosshairColor, 0f, 0f);
            GUI.DrawTexture(new Rect(center.x + gap, center.y - halfThickness, length, thickness),
                Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, CrosshairColor, 0f, 0f);

            // 上、下两段竖直短线。
            GUI.DrawTexture(new Rect(center.x - halfThickness, center.y - gap - length, thickness, length),
                Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, CrosshairColor, 0f, 0f);
            GUI.DrawTexture(new Rect(center.x - halfThickness, center.y + gap, thickness, length),
                Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, CrosshairColor, 0f, 0f);
        }

        // 在准星四周绘制四条斜向短线作为命中标记，使用当前命中类型颜色。
        private void DrawHitMarker(Vector2 center, float gap, float length, float thickness)
        {
            var innerRadius = gap + length * 0.5f;
            var tickLength = length;
            var localRect = new Rect(center.x + innerRadius, center.y - thickness * 0.5f, tickLength, thickness);

            // 四个方向分别旋转 45、135、225、315 度形成叉形标记。
            DrawRotated(center, 45f, localRect, markerColor);
            DrawRotated(center, 135f, localRect, markerColor);
            DrawRotated(center, 225f, localRect, markerColor);
            DrawRotated(center, 315f, localRect, markerColor);
        }

        // 以指定中心旋转 GUI 后绘制矩形，并恢复原 GUI 矩阵避免影响后续绘制。
        private static void DrawRotated(Vector2 pivot, float angleDegrees, Rect localRect, Color color)
        {
            var matrix = GUI.matrix;
            GUIUtility.RotateAroundPivot(angleDegrees, pivot);
            GUI.DrawTexture(localRect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, color, 0f, 0f);
            GUI.matrix = matrix;
        }
    }
}
