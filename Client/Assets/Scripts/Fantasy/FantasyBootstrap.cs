using System;
using System.IO;
using System.Threading.Tasks;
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

        // 主场景内的界面状态：资源启动、资源错误、登录、世界加载、对局与断线
        private enum UiState
        {
            Starting,
            ResourceError,
            Login,
            LoadingWorld,
            InGame,
            Disconnected
        }

        // 当前界面状态
        private UiState state = UiState.Starting;

        // 应用级资源服务，跨登录、断线和重连保持资源包
        private ClientResourceService resourceService;

        // 登录前显示的资源初始化、下载进度与失败重试界面
        private ResourceStartupUI startupUI;

        // 启动资源流程代次，用于忽略销毁或重试后的迟到结果
        private int startupGeneration;

        // 单局世界初始化代次，用于忽略断线或清理后的迟到结果
        private int worldGeneration;

        // 是否正在执行资源启动或重试，避免重复点击
        private bool initializingResources;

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

        // 单局表现资源句柄集合，在本局对象全部销毁后释放
        private WorldAssetSet worldAssets;

        // 本地玩家角色外观绑定器，替换原胶囊表现
        private HeroVisualBinder localHero;

        // 跟随本地玩家的主相机
        private Camera followCamera;

        // 初始化 Fantasy 框架和服务器地址，然后先执行应用级资源启动流程
        private void Start()
        {
            // 使用完整类型名，避免与当前命名空间 FPSGame.Client 冲突
            Fantasy.Client.Start();
            Debug.Log("[Fantasy] Client started");
            serverEndpoint = ServerEndpointResolver.Resolve();

            resourceService = new ClientResourceService();
            startupUI = new ResourceStartupUI();
            StartResourceInitialization();
        }

        // 在启动错误界面点击重试后重新执行应用级资源初始化和更新检查
        private void HandleResourceRetry()
        {
            if (state != UiState.ResourceError || initializingResources)
            {
                return;
            }

            StartResourceInitialization();
        }

        // 启动或重试应用级资源初始化，成功后创建连接对象并显示登录界面
        private async void StartResourceInitialization()
        {
            if (initializingResources || resourceService == null)
            {
                return;
            }

            int generation = ++startupGeneration;
            initializingResources = true;
            state = UiState.Starting;
            startupUI?.Reset();
            try
            {
                bool ready = await resourceService.InitializeAsync();
                if (generation != startupGeneration || resourceService == null)
                {
                    return;
                }

                if (!ready)
                {
                    state = UiState.ResourceError;
                    return;
                }

                CreateSessionObjects();
                state = UiState.Login;
                loginForm.Show(string.Empty);
            }
            catch (Exception exception)
            {
                if (generation != startupGeneration)
                {
                    return;
                }

                Debug.LogError($"[Resource] 启动流程异常: {exception}");
                state = UiState.ResourceError;
            }
            finally
            {
                if (generation == startupGeneration)
                {
                    initializingResources = false;
                }
            }
        }

        // 在资源系统就绪后创建连接、登录表单与断线覆盖层
        private void CreateSessionObjects()
        {
            if (connection == null)
            {
                connection = new FantasyConnection();
                connection.Disconnected += HandleDisconnected;
            }

            if (loginForm == null)
            {
                loginForm = new LoginForm();
            }

            if (disconnectOverlay == null)
            {
                disconnectOverlay = new DisconnectOverlay();
            }
        }

        // 开始一次新的单局世界加载并返回用于校验迟到结果的代次
        private int BeginWorldLoad()
        {
            worldGeneration++;
            return worldGeneration;
        }

        // 使用表单提交的账号密码连接登录，成功加载世界后进入对局
        private async void HandleLoginSubmit(string account, string password)
        {
            if (connecting || state != UiState.Login || connection == null)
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

                // 登录成功先隐藏表单，再异步加载关卡、表现资源和世界对象
                loginForm.Hide();
                int generation = BeginWorldLoad();
                state = UiState.LoadingWorld;
                bool worldReady = await InitializeWorldAsync(generation);

                // 加载期间断线或销毁世界时由新状态处理，不再覆盖当前界面
                if (generation != worldGeneration || state != UiState.LoadingWorld)
                {
                    return;
                }

                if (!worldReady)
                {
                    CleanupWorld();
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
                bool worldLoadFailed = state == UiState.LoadingWorld;
                if (worldLoadFailed)
                {
                    CleanupWorld();
                    state = UiState.Login;
                    loginForm?.Show(rememberedAccount);
                    loginForm?.ShowError(WorldInitErrorText);
                }

                connection?.Dispose();
                connecting = false;
                if (!worldLoadFailed && loginForm != null && state == UiState.Login)
                {
                    loginForm.ShowError("无法连接服务器");
                }
            }
        }

        // 断线后点击重连，复用内存中的账号密码重新登录并重新初始化世界
        private async void HandleReconnect()
        {
            if (connecting || state != UiState.Disconnected || connection == null)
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

                int generation = BeginWorldLoad();
                state = UiState.LoadingWorld;
                bool worldReady = await InitializeWorldAsync(generation);
                if (generation != worldGeneration || state != UiState.LoadingWorld)
                {
                    return;
                }

                if (!worldReady)
                {
                    CleanupWorld();
                    connection.Dispose();
                    connecting = false;
                    state = UiState.Disconnected;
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
                bool worldLoadFailed = state == UiState.LoadingWorld;
                if (worldLoadFailed)
                {
                    CleanupWorld();
                    state = UiState.Disconnected;
                }

                connection?.Dispose();
                connecting = false;
                if (state == UiState.Disconnected && disconnectOverlay != null)
                {
                    disconnectOverlay.ShowError(worldLoadFailed ? WorldInitErrorText : "无法连接服务器");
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
            CleanupWorld();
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
            if ((state == UiState.Starting || state == UiState.ResourceError) && startupUI != null)
            {
                startupUI.Draw(resourceService, HandleResourceRetry);
                return;
            }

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

        // 读取内置关卡并异步加载单局资源，成功后才创建预测、视图和战斗表现对象
        private async Task<bool> InitializeWorldAsync(int generation)
        {
            if (generation != worldGeneration || state != UiState.LoadingWorld ||
                connection == null || resourceService == null || resourceService.Package == null)
            {
                return false;
            }

            LevelData data;
            CollisionWorld collision;
            try
            {
                // 客户端统一从随包 Resources 读取关卡，避免 Android 无法使用普通文件路径。
                var assetPath = "Levels/" + LevelSceneName;
                var levelAsset = Resources.Load<TextAsset>(assetPath);
                if (levelAsset == null)
                {
                    throw new InvalidDataException($"Level resource not found: {assetPath}");
                }

                var json = levelAsset.text;
                data = JsonUtility.FromJson<LevelData>(json);
                if (data == null)
                {
                    throw new InvalidDataException($"Level resource is empty: {assetPath}");
                }

                collision = CollisionWorld.FromLevel(data);
            }
            catch (Exception e)
            {
                // 关卡加载失败时由调用方清理并回到对应界面显示错误
                Debug.LogError($"[Level] load failed: {e}");
                return false;
            }

            // 按登录返回的英雄编号查找共享配置，未知编号时不继续加载单局表现资源
            if (!HeroConfig.TryGet(connection.HeroId, out var heroConfig))
            {
                Debug.LogError($"[Hero] 未找到英雄配置 heroId={connection.HeroId}");
                return false;
            }

            WorldAssetSet candidateAssets = new WorldAssetSet();
            bool assetsLoaded = await candidateAssets.LoadAsync(resourceService.Package);

            // 加载期间发生断线、重试或销毁时丢弃本次结果并立即释放句柄
            if (generation != worldGeneration || state != UiState.LoadingWorld)
            {
                candidateAssets.Dispose();
                return false;
            }

            if (!assetsLoaded)
            {
                return false;
            }

            worldAssets = candidateAssets;
            predictedPlayer = new PredictedPlayer(collision);
            predictedPlayer.SetPlayerId(connection.PlayerId);
            shotEffects = new ShotEffects(worldAssets.ShotEffectPrefab, worldAssets.CapsuleBaseMaterial);
            hitMarkerUI = new HitMarkerUI(worldAssets.CrosshairSprite);
            healthHUD = new HealthHUD();

            // 用角色与武器外观替换原胶囊表现，装配失败时清理已创建的表现对象
            localHero = new HeroVisualBinder(worldAssets, heroConfig, "LocalHero",
                predictedPlayer.Position.X, predictedPlayer.Position.Y, predictedPlayer.Position.Z, predictedPlayer.Yaw);
            if (!localHero.IsValid)
            {
                return false;
            }

            // 开火输入复用同一套特效、命中标记与本地角色枪口
            inputSampler = new InputSampler(connection, predictedPlayer);
            combatInput = new CombatInput(connection, predictedPlayer, shotEffects, hitMarkerUI, localHero);
            entityViewManager = new EntityViewManager(worldAssets);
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
            // 只有已进入世界或正在加载世界时显示断线覆盖层
            if (state != UiState.InGame && state != UiState.LoadingWorld)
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
            // 先递增代次，使仍在等待的异步世界加载完成后直接丢弃结果
            worldGeneration++;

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

            // 先销毁全部远端与本地角色实例，再释放单局资源句柄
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

            if (worldAssets != null)
            {
                worldAssets.Dispose();
                worldAssets = null;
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
            startupGeneration++;
            initializingResources = false;
            CleanupWorld();
            resourceService?.Dispose();
            resourceService = null;
            startupUI = null;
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
