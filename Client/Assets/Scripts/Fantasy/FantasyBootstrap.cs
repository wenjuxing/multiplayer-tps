using System;
using System.IO;
using Fantasy;
using FPSGame.Shared.Config;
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

        // 远端玩家插值缓冲时间，渲染时刻为当前本地时间减去该值，单位为秒
        private const float InterpolationDelaySeconds = 0.12f;

        // 当前客户端连接，停止 Play 时关闭
        private FantasyConnection connection;

        // 登录表单，登录成功后隐藏
        private LoginForm loginForm;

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

        // 角色与敌人外观资源加载器，会话期间持有角色、敌人、武器与动画包
        private CharacterAssetLoader characterAssets;

        // 本地玩家角色外观绑定器，替换原胶囊表现
        private HeroVisualBinder localHero;

        // 跟随本地玩家的主相机
        private Camera followCamera;

        // 创建 [Fantasy] 宿主对象、连接与登录表单，等待玩家输入账号密码
        private void Start()
        {
            // 使用完整类型名，避免与当前命名空间 FPSGame.Client 冲突
            Fantasy.Client.Start();
            Debug.Log("[Fantasy] Client started");

            connection = new FantasyConnection();
            connection.Disconnected += HandleDisconnected;
            loginForm = new LoginForm();
        }

        // 使用表单提交的账号密码连接登录，成功进入世界，失败在表单显示文案
        private async void HandleLoginSubmit(string account, string password)
        {
            try
            {
                var success = await connection.ConnectAsync("127.0.0.1", 20000, account, password);

                // 异步等待期间场景可能已销毁并清理表单，此时不再继续操作表现层
                if (loginForm == null)
                {
                    return;
                }

                if (!success)
                {
                    loginForm.ShowError(connection.LastLoginError);
                    return;
                }

                // 登录成功先隐藏表单，再初始化移动与表现世界
                loginForm.Hide();
                InitializeWorld();
            }
            catch (Exception e)
            {
                // 连接超时或服务器未启动时显示错误文案，允许玩家修改后重试
                Debug.LogError($"[Fantasy] Connect failed: {e}");
                connection?.Dispose();
                loginForm?.ShowError("无法连接服务器");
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

        // 在 IMGUI 中绘制登录表单，进入世界后绘制准星、命中标记与血量 HUD
        private void OnGUI()
        {
            if (loginForm != null && loginForm.Visible)
            {
                loginForm.Draw(HandleLoginSubmit);
                return;
            }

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

            // 读取关卡后先加载角色与敌人资源，失败时保持连接但不初始化角色与预测
            characterAssets = new CharacterAssetLoader();
            if (!characterAssets.Load())
            {
                characterAssets.Dispose();
                characterAssets = null;
                return;
            }

            predictedPlayer = new PredictedPlayer(collision);
            predictedPlayer.SetPlayerId(connection.PlayerId);
            shotEffects = new ShotEffects();
            hitMarkerUI = new HitMarkerUI();
            healthHUD = new HealthHUD();

            // 按登录返回的英雄编号查找共享配置，未知编号时不创建角色外观
            if (!HeroConfig.TryGet(connection.HeroId, out var heroConfig))
            {
                Debug.LogError($"[Hero] 未找到英雄配置 heroId={connection.HeroId}");
                CleanupWorld();
                return;
            }

            // 用角色与武器外观替换原胶囊表现，装配失败时清理已创建的表现对象
            localHero = new HeroVisualBinder(characterAssets, heroConfig, "LocalHero",
                predictedPlayer.Position.X, predictedPlayer.Position.Y, predictedPlayer.Position.Z, predictedPlayer.Yaw);
            if (!localHero.IsValid)
            {
                CleanupWorld();
                return;
            }

            // 开火输入复用同一套特效、命中标记与本地角色枪口
            inputSampler = new InputSampler(connection, predictedPlayer);
            combatInput = new CombatInput(connection, predictedPlayer, shotEffects, hitMarkerUI, localHero);
            entityViewManager = new EntityViewManager(characterAssets);
            connection.SnapshotReceived += HandleSnapshot;
            connection.EnemyEventReceived += HandleEnemyEvent;

            followCamera = Camera.main;

            // 相机采用刚性跟随，由 UpdatePresentation 直接对齐到角色位置与固定俯视角
            UpdatePresentation();
            Debug.Log($"[World] local player ready playerId={connection.PlayerId} heroId={connection.HeroId} spawn={predictedPlayer.Position} boxes={collision.BoxCount} capsules={collision.CapsuleCount}");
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

        // 收到服务端敌人事件后交给视图管理器触发攻击动画或受击、死亡特效
        private void HandleEnemyEvent(long enemyId, uint eventType)
        {
            entityViewManager?.HandleEnemyEvent(enemyId, eventType, shotEffects);
        }

        // 服务端断开时清理本地玩家与输入
        private void HandleDisconnected(SessionDisconnectReason reason)
        {
            CleanupWorld();
        }

        // 把预测位置的帧间插值结果、朝向与存活状态同步到本地角色外观和第三人称跟随相机
        private void UpdatePresentation()
        {
            if (predictedPlayer == null)
            {
                return;
            }

            // 预测按 30 Hz 固定步进推进，这里按帧累计比例在相邻两步之间插值，避免角色逐帧跳动
            var alpha = inputSampler != null ? inputSampler.RenderAlpha : 1f;
            var position = predictedPlayer.SampleRenderPosition(alpha);
            var renderYaw = predictedPlayer.SampleRenderYaw(alpha);
            if (localHero != null)
            {
                localHero.SetTransform(position.X, position.Y, position.Z, renderYaw);
                localHero.SetAlive(predictedPlayer.IsAlive);
                localHero.SetLocomotion(predictedPlayer.Velocity, predictedPlayer.Yaw);
                localHero.Tick(Time.deltaTime);
            }

            // 相机刚性跟随插值后的角色位置，固定俯视角且无阻尼滞后，避免横向移动时角色在屏幕上残留滑行
            if (followCamera != null)
            {
                followCamera.transform.position = ToVector3(position) + CameraOffset;
                followCamera.transform.rotation = Quaternion.Euler(CameraPitchDegrees, 0f, 0f);
            }
        }

        // 按本地时钟回退固定延迟得到每帧前进的渲染时刻，更新远端视图插值
        private void UpdateRemoteViews()
        {
            if (entityViewManager == null || connection == null)
            {
                return;
            }

            var snapshots = connection.Snapshots;
            if (snapshots == null || snapshots.Latest == null)
            {
                return;
            }

            // 渲染时刻随帧时间连续前进，不因快照到达时刻而冻结或跳变
            var renderTime = Time.timeAsDouble - InterpolationDelaySeconds;
            entityViewManager.UpdateViews(snapshots, renderTime, Time.deltaTime);
        }

        // 清理特效、界面、本地胶囊、输入采样与远端视图
        private void CleanupWorld()
        {
            if (connection != null)
            {
                connection.SnapshotReceived -= HandleSnapshot;
                connection.EnemyEventReceived -= HandleEnemyEvent;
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

            // 先销毁全部远端与本地角色实例，再释放角色资源包
            if (entityViewManager != null)
            {
                entityViewManager.Clear();
                entityViewManager = null;
            }

            if (localHero != null)
            {
                localHero.Dispose();
                localHero = null;
            }

            if (characterAssets != null)
            {
                characterAssets.Dispose();
                characterAssets = null;
            }

            inputSampler = null;
            combatInput = null;
            predictedPlayer = null;
            followCamera = null;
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
            loginForm = null;
            if (connection != null)
            {
                connection.Disconnected -= HandleDisconnected;
                connection.Dispose();
                connection = null;
            }
        }
    }
}
