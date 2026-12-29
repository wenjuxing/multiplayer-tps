using System;
using System.IO;
using Fantasy;
using FPSGame.Shared.Config;
using FPSGame.Shared.Level;
using FPSGame.Shared.Simulation;
using UnityEngine;

namespace FPSGame.Client
{
    // 启动 Fantasy 客户端并驱动单场景内的登录、对局与断线重连状态流转
    public sealed class FantasyBootstrap : MonoBehaviour
    {
        // 关卡文件名，与服务端 Data/Levels 下的导出文件一致
        private const string LevelSceneName = "FantasyArena";

        // 登录成功但关卡或角色资源初始化失败时的提示文案
        private const string WorldInitErrorText = "关卡或角色资源加载失败";

        // 第三人称相机相对胶囊中心的后上方偏移，使每个客户端都能看到本地胶囊，单位为米
        private static readonly Vector3 CameraOffset = new Vector3(0f, 1.6f, -3.8f);

        // 第三人称相机固定向下俯视角度，让胶囊位于画面中下部，单位为度
        private const float CameraPitchDegrees = 15f;

        // 远端玩家插值缓冲时间，渲染时刻为当前本地时间减去该值，单位为秒
        private const float InterpolationDelaySeconds = 0.12f;

        // 主场景内的界面状态：登录、对局与断线
        private enum UiState
        {
            Login,
            InGame,
            Disconnected
        }

        // 当前界面状态
        private UiState state = UiState.Login;

        // 当前客户端连接，断线后可复用重连，停止 Play 时关闭
        private FantasyConnection connection;

        // 本次运行解析出的服务器地址，首次登录与断线重连共同复用
        private ServerEndpoint serverEndpoint;

        // 登录表单，登录成功后隐藏，返回登录时重新显示
        private LoginForm loginForm;

        // 断线覆盖层，断线后显示重连与返回登录按钮
        private DisconnectOverlay disconnectOverlay;

        // 最近一次成功登录的规范化账号，仅在内存中保存，用于重连与返回登录时预填
        private string rememberedAccount = string.Empty;

        // 最近一次成功登录的密码，仅在内存中保存用于手动重连，不写盘也不输出日志
        private string rememberedPassword = string.Empty;

        // 是否正在等待登录或重连响应，避免重复提交
        private bool connecting;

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

        // 创建 [Fantasy] 宿主对象、连接、登录表单与断线覆盖层，进入登录态
        private void Start()
        {
            // 使用完整类型名，避免与当前命名空间 FPSGame.Client 冲突
            Fantasy.Client.Start();
            Debug.Log("[Fantasy] Client started");
            serverEndpoint = ServerEndpointResolver.Resolve();

            connection = new FantasyConnection();
            connection.Disconnected += HandleDisconnected;
            loginForm = new LoginForm();
            disconnectOverlay = new DisconnectOverlay();
            state = UiState.Login;
        }

        // 使用表单提交的账号密码连接登录，成功进入对局，失败在表单显示文案
        private async void HandleLoginSubmit(string account, string password)
        {
            if (connecting)
            {
                return;
            }

            connecting = true;
            try
            {
                var success = await connection.ConnectAsync(serverEndpoint.Host, serverEndpoint.Port, account, password);

                // 异步等待期间场景可能已销毁并清理表单，此时不再继续操作表现层
                if (loginForm == null || state != UiState.Login)
                {
                    return;
                }

                if (!success)
                {
                    connecting = false;
                    loginForm.ShowError(connection.LastLoginError);
                    return;
                }

                // 登录成功只在内存中保留规范化账号与提交密码，用于手动重连，不写盘也不打印日志
                rememberedAccount = connection.Account;
                rememberedPassword = password;

                // 登录成功先隐藏表单，再初始化移动与表现世界
                loginForm.Hide();
                if (!InitializeWorld())
                {
                    connecting = false;
                    connection.Dispose();
                    rememberedPassword = string.Empty;
                    state = UiState.Login;
                    loginForm.Show(rememberedAccount);
                    loginForm.ShowError(WorldInitErrorText);
                    return;
                }

                state = UiState.InGame;
                connecting = false;
            }
            catch (Exception e)
            {
                // 连接超时或服务器未启动时显示错误文案，允许玩家修改后重试
                Debug.LogError($"[Fantasy] Connect failed: {e}");
                connection?.Dispose();
                connecting = false;
                if (loginForm != null && state == UiState.Login)
                {
                    loginForm.ShowError("无法连接服务器");
                }
            }
        }

        // 断线后点击重连，复用内存中的账号密码重新登录并重新初始化世界
        private async void HandleReconnect()
        {
            if (connecting || state != UiState.Disconnected)
            {
                return;
            }

            // 没有可复用的内存凭据时直接回到登录界面
            if (string.IsNullOrEmpty(rememberedAccount) || string.IsNullOrEmpty(rememberedPassword))
            {
                ReturnToLogin();
                return;
            }

            connecting = true;
            disconnectOverlay?.SetConnecting(true);
            try
            {
                var success = await connection.ConnectAsync(
                    serverEndpoint.Host, serverEndpoint.Port, rememberedAccount, rememberedPassword);

                // 异步等待期间场景可能已销毁或界面已切换，此时不再继续操作表现层
                if (state != UiState.Disconnected || disconnectOverlay == null)
                {
                    return;
                }

                if (!success)
                {
                    connecting = false;
                    disconnectOverlay.ShowError(connection.LastLoginError);
                    return;
                }

                if (!InitializeWorld())
                {
                    connection.Dispose();
                    connecting = false;
                    disconnectOverlay.ShowError(WorldInitErrorText);
                    return;
                }

                disconnectOverlay.Hide();
                state = UiState.InGame;
                connecting = false;
            }
            catch (Exception e)
            {
                // 服务端未恢复时在覆盖层显示错误，允许再次重试或返回登录
                Debug.LogError($"[Fantasy] Reconnect failed: {e}");
                connection?.Dispose();
                connecting = false;
                if (state == UiState.Disconnected && disconnectOverlay != null)
                {
                    disconnectOverlay.ShowError("无法连接服务器");
                }
            }
        }

        // 断线后点击返回登录，释放连接与内存密码并重新显示登录表单
        private void ReturnToLogin()
        {
            if (state != UiState.Disconnected)
            {
                return;
            }

            connecting = false;
            connection?.Dispose();
            var account = rememberedAccount;
            rememberedPassword = string.Empty;
            disconnectOverlay?.Hide();
            state = UiState.Login;
            loginForm?.Show(account);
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

        // 在 IMGUI 中绘制登录表单、断线覆盖层，对局中绘制准星、命中标记与血量 HUD
        private void OnGUI()
        {
            if (loginForm != null && loginForm.Visible)
            {
                loginForm.Draw(HandleLoginSubmit);
                return;
            }

            if (disconnectOverlay != null && disconnectOverlay.Visible)
            {
                disconnectOverlay.Draw(HandleReconnect, ReturnToLogin);
                return;
            }

            if (state != UiState.InGame || hitMarkerUI == null || healthHUD == null)
            {
                return;
            }

            // 只有已收到包含本地玩家的快照且存活时才显示准星与命中标记
            var localAlive = predictedPlayer != null && predictedPlayer.HasSnapshot && predictedPlayer.IsAlive;
            hitMarkerUI.Draw(localAlive);
            healthHUD.Draw();
        }

        // 读取关卡 JSON 构建共享碰撞，创建预测对象、角色外观与相机跟随，失败时清理并返回 false
        private bool InitializeWorld()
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
                // 关卡加载失败时清理世界，由调用方回到对应界面显示错误
                Debug.LogError($"[Level] load failed: {e}");
                CleanupWorld();
                return false;
            }

            // 读取关卡后先加载角色与敌人资源，失败时清理世界并返回 false
            characterAssets = new CharacterAssetLoader();
            if (!characterAssets.Load())
            {
                characterAssets.Dispose();
                characterAssets = null;
                CleanupWorld();
                return false;
            }

            predictedPlayer = new PredictedPlayer(collision);
            predictedPlayer.SetPlayerId(connection.PlayerId);
            shotEffects = new ShotEffects();
            hitMarkerUI = new HitMarkerUI();
            healthHUD = new HealthHUD();

            // 按登录返回的英雄编号查找共享配置，未知编号时清理世界并通知调用方
            if (!HeroConfig.TryGet(connection.HeroId, out var heroConfig))
            {
                Debug.LogError($"[Hero] 未找到英雄配置 heroId={connection.HeroId}");
                CleanupWorld();
                return false;
            }

            // 用角色与武器外观替换原胶囊表现，装配失败时清理已创建的表现对象
            localHero = new HeroVisualBinder(characterAssets, heroConfig, "LocalHero",
                predictedPlayer.Position.X, predictedPlayer.Position.Y, predictedPlayer.Position.Z, predictedPlayer.Yaw);
            if (!localHero.IsValid)
            {
                CleanupWorld();
                return false;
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
            return true;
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

        // 对局中服务端断开时清理本地世界并显示断线覆盖层
        private void HandleDisconnected(SessionDisconnectReason reason)
        {
            // 登录阶段的断线由连接失败流程处理，不叠加覆盖层
            if (state != UiState.InGame)
            {
                return;
            }

            CleanupWorld();
            connecting = false;
            state = UiState.Disconnected;
            disconnectOverlay?.Show();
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

        // 清理特效、界面、本地角色、输入采样与远端视图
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

        // 停止 Play 或销毁对象时清理并关闭连接，同时清空内存凭据
        private void OnDestroy()
        {
            CleanupWorld();
            connecting = false;
            rememberedAccount = string.Empty;
            rememberedPassword = string.Empty;
            loginForm = null;
            disconnectOverlay = null;
            if (connection != null)
            {
                connection.Disconnected -= HandleDisconnected;
                connection.Dispose();
                connection = null;
            }
        }
    }
}
