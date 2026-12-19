using System;
using System.IO;
using Fantasy;
using FPSGame.Shared.Level;
using FPSGame.Shared.Simulation;
using UnityEngine;

namespace FPSGame.Client
{
    // 启动 Fantasy 客户端，连接本地开发服并驱动单玩家移动预测与简单表现
    public sealed class FantasyBootstrap : MonoBehaviour
    {
        // 关卡文件名，与服务端 Data/Levels 下的导出文件一致
        private const string LevelSceneName = "TestScene";

        // 第三人称相机相对胶囊中心的后上方偏移，使每个客户端都能看到本地胶囊，单位为米
        private static readonly Vector3 CameraOffset = new Vector3(0f, 1.6f, -3.8f);

        // 第三人称相机固定向下俯视角度，让胶囊位于画面中下部，单位为度
        private const float CameraPitchDegrees = 15f;

        // 相机跟随的平滑时间，移动时本地胶囊相对画面产生可见位移，停下后相机缓缓追上，单位为秒
        private const float CameraFollowSmoothTime = 0.25f;

        // 远端玩家插值缓冲时间，渲染时刻为最新快照接收时间减去该值
        private const float InterpolationDelaySeconds = 0.12f;

        // 当前客户端连接，停止 Play 时关闭
        private FantasyConnection connection;

        // 本地玩家的预测与回滚重放
        private PredictedPlayer predictedPlayer;

        // 远端玩家视图的创建、插值更新与清理
        private EntityViewManager entityViewManager;

        // 30 Hz 输入采样与发送
        private InputSampler inputSampler;

        // 左键开火请求与响应日志
        private CombatInput combatInput;

        // 开火特效与占位音效的播放和清理
        private ShotEffects shotEffects;

        // 准星与命中标记的绘制和计时
        private HitMarkerUI hitMarkerUI;

        // 本地血量与死亡倒计时 HUD
        private HealthHUD healthHUD;

        // 简单胶囊本地玩家对象
        private GameObject localPlayer;

        // 本地胶囊使用的运行时材质，清理时释放
        private Material localPlayerMaterial;

        // 跟随本地玩家的主相机
        private Camera followCamera;

        // 相机平滑跟随的当前速度，供 Vector3.SmoothDamp 跨帧计算
        private Vector3 cameraVelocity;

        // 创建 [Fantasy] 宿主对象、连接登录并初始化移动世界
        private async void Start()
        {
            try
            {
                // 使用完整类型名，避免与当前命名空间 FPSGame.Client 冲突
                Fantasy.Client.Start();
                Debug.Log("[Fantasy] Client started");

                connection = new FantasyConnection();
                connection.Disconnected += HandleDisconnected;
                await connection.ConnectAsync("127.0.0.1", 20000);

                // 登录失败时 ConnectAsync 已释放连接，不初始化移动世界
                if (connection.Session == null)
                {
                    return;
                }

                InitializeWorld();
            }
            catch (Exception e)
            {
                // 连接超时或服务器未启动时打印原因，不留下未处理异常
                Debug.LogError($"[Fantasy] Connect failed: {e}");
                CleanupWorld();
                connection?.Dispose();
                connection = null;
            }
        }

        // 每帧驱动输入采样、本地预测与表现层更新
        private void Update()
        {
            // 本地玩家存活时才驱动移动输入与开火；死亡期间暂停采样、预测与开火请求
            if (predictedPlayer != null && predictedPlayer.IsAlive)
            {
                if (inputSampler != null)
                {
                    inputSampler.Update(Time.deltaTime);
                }

                if (combatInput != null)
                {
                    combatInput.Update();
                }
            }

            // 表现层每帧推进特效寿命、命中标记计时与快照血量 HUD
            if (shotEffects != null)
            {
                shotEffects.Update(Time.deltaTime);
            }

            if (hitMarkerUI != null)
            {
                hitMarkerUI.Update(Time.deltaTime);
            }

            if (healthHUD != null)
            {
                healthHUD.Update(predictedPlayer, Time.timeAsDouble);
            }

            UpdatePresentation();
            UpdateRemoteViews();
        }

        // 在 IMGUI 中绘制准星、命中标记与血量 HUD，本地死亡或尚无快照时隐藏准星与标记
        private void OnGUI()
        {
            if (hitMarkerUI == null || healthHUD == null)
            {
                return;
            }

            // 只有已收到包含本地玩家的快照且存活时才显示准星与命中标记
            var localAlive = predictedPlayer != null && predictedPlayer.HasSnapshot && predictedPlayer.IsAlive;
            hitMarkerUI.Draw(localAlive);
            healthHUD.Draw();
        }

        // 读取关卡 JSON 构建共享碰撞，创建预测对象、胶囊本地玩家与相机跟随
        private void InitializeWorld()
        {
            LevelData data;
            CollisionWorld collision;
            try
            {
                // Windows 编辑器与出包可直接按文件路径读取 StreamingAssets 中的关卡
                var path = Path.Combine(Application.streamingAssetsPath, "Levels", LevelSceneName + ".json");
                if (!File.Exists(path))
                {
                    throw new FileNotFoundException("Level file not found", path);
                }

                var json = File.ReadAllText(path);
                data = JsonUtility.FromJson<LevelData>(json);
                if (data == null)
                {
                    throw new InvalidDataException($"Level file is empty: {path}");
                }

                collision = CollisionWorld.FromLevel(data);
            }
            catch (Exception e)
            {
                // 关卡加载失败时保持连接，但不启动预测与输入
                Debug.LogError($"[Level] load failed: {e}");
                return;
            }

            predictedPlayer = new PredictedPlayer(collision);
            predictedPlayer.SetPlayerId(connection.PlayerId);
            shotEffects = new ShotEffects();
            hitMarkerUI = new HitMarkerUI();
            healthHUD = new HealthHUD();

            // 开火输入复用同一套特效与命中标记对象，保证响应能立即驱动表现
            inputSampler = new InputSampler(connection, predictedPlayer);
            combatInput = new CombatInput(connection, predictedPlayer, shotEffects, hitMarkerUI);
            entityViewManager = new EntityViewManager();
            connection.SnapshotReceived += HandleSnapshot;

            // 创建简单胶囊表示本地玩家，缩放对应共享胶囊半径 0.4 与高度 1.8
            localPlayer = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            localPlayer.name = "LocalPlayer";
            localPlayer.transform.localScale = new Vector3(
                PlayerMotor.PlayerRadius * 2f,
                PlayerMotor.PlayerHeight * 0.5f,
                PlayerMotor.PlayerRadius * 2f);

            // 移除胶囊自带碰撞体，移动完全由共享模拟计算
            var primitiveCollider = localPlayer.GetComponent<Collider>();
            if (primitiveCollider != null)
            {
                Destroy(primitiveCollider);
            }

            // 使用 URP Lit 模板材质显示白色本地胶囊，避免默认材质在 URP 下显示为粉红色
            var localRenderer = localPlayer.GetComponent<Renderer>();
            if (localRenderer != null)
            {
                localPlayerMaterial = RemotePlayerView.CreateMaterial(Color.white);
                localRenderer.sharedMaterial = localPlayerMaterial;
            }

            localPlayer.transform.position = ToVector3(predictedPlayer.Position);
            followCamera = Camera.main;

            // 初始化时相机直接放到目标位置，避免开场从场景初始位置缓慢滑入
            cameraVelocity = Vector3.zero;
            if (followCamera != null)
            {
                followCamera.transform.position = localPlayer.transform.position + CameraOffset;
                followCamera.transform.rotation = Quaternion.Euler(CameraPitchDegrees, 0f, 0f);
            }

            UpdatePresentation();
            Debug.Log($"[World] local player ready playerId={connection.PlayerId} spawn={predictedPlayer.Position} boxes={collision.BoxCount} capsules={collision.CapsuleCount}");
        }

        // 收到快照后执行本地预测回滚，并刷新远端玩家实体集合
        private void HandleSnapshot(SnapshotFrame frame)
        {
            if (predictedPlayer != null)
            {
                predictedPlayer.ApplySnapshot(frame);
            }

            // 本地玩家在视图管理器内被排除，只为其他玩家创建或刷新视图
            if (entityViewManager != null && connection != null)
            {
                entityViewManager.Apply(frame, connection.PlayerId);
            }
        }

        // 服务端断开时清理本地玩家与输入
        private void HandleDisconnected(SessionDisconnectReason reason)
        {
            CleanupWorld();
        }

        // 把预测位置与固定朝向同步到胶囊和第三人称跟随相机
        private void UpdatePresentation()
        {
            if (predictedPlayer == null)
            {
                return;
            }

            var position = ToVector3(predictedPlayer.Position);
            if (localPlayer != null)
            {
                localPlayer.transform.position = position;
            }

            // 相机以平滑阻尼跟随胶囊后上方的目标位置，固定俯视角不随鼠标旋转
            if (followCamera != null)
            {
                var targetPosition = position + CameraOffset;
                followCamera.transform.position = Vector3.SmoothDamp(
                    followCamera.transform.position, targetPosition, ref cameraVelocity, CameraFollowSmoothTime,
                    Mathf.Infinity, Time.deltaTime);
                followCamera.transform.rotation = Quaternion.Euler(CameraPitchDegrees, 0f, 0f);
            }
        }

        // 按最新快照接收时间减去固定延迟得到渲染时刻，更新远端视图插值
        private void UpdateRemoteViews()
        {
            if (entityViewManager == null || connection == null)
            {
                return;
            }

            var snapshots = connection.Snapshots;
            var latest = snapshots != null ? snapshots.Latest : null;
            if (latest == null)
            {
                return;
            }

            // 渲染时刻只随最新快照接收时间前进，没有新快照时远端视图自然冻结
            var renderTime = latest.ReceiveTime - InterpolationDelaySeconds;
            entityViewManager.UpdateViews(snapshots, renderTime);
        }

        // 清理特效、界面、本地胶囊、输入采样与远端视图
        private void CleanupWorld()
        {
            if (connection != null)
            {
                connection.SnapshotReceived -= HandleSnapshot;
            }

            // 立即销毁全部特效对象、材质与音源，并隐藏 HUD 与准星
            if (shotEffects != null)
            {
                shotEffects.Dispose();
                shotEffects = null;
            }

            if (hitMarkerUI != null)
            {
                hitMarkerUI.Reset();
                hitMarkerUI = null;
            }

            if (healthHUD != null)
            {
                healthHUD.Reset();
                healthHUD = null;
            }

            // 销毁全部远端胶囊并清空视图表
            if (entityViewManager != null)
            {
                entityViewManager.Clear();
                entityViewManager = null;
            }

            if (localPlayer != null)
            {
                Destroy(localPlayer);
                localPlayer = null;
            }

            if (localPlayerMaterial != null)
            {
                Destroy(localPlayerMaterial);
                localPlayerMaterial = null;
            }

            inputSampler = null;
            combatInput = null;
            predictedPlayer = null;
            followCamera = null;
            cameraVelocity = Vector3.zero;
        }

        // 把共享向量转换为 Unity 向量用于显示
        private static Vector3 ToVector3(Vec3 value)
        {
            return new Vector3(value.X, value.Y, value.Z);
        }

        // 停止 Play 或销毁对象时清理并关闭连接
        private void OnDestroy()
        {
            CleanupWorld();
            if (connection != null)
            {
                connection.Disconnected -= HandleDisconnected;
                connection.Dispose();
                connection = null;
            }
        }
    }
}
