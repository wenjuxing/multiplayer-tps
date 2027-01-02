# Multiplayer-TPS 项目架构与模块介绍

## 1. 项目概览

Multiplayer-TPS 是使用 Unity 6（`6000.3.6f1`）客户端和 .NET 10（`net10.0`）纯 C# 控制台服务端开发的多人联机 FPS。客户端与服务端通过 Fantasy-Next `1.0.5` 的 KCP 通信：服务端做权威模拟（逻辑 30 Hz、快照 20 Hz），客户端负责输入采样、本地预测、远端插值与表现；协议由 `Tools/Protocol` 单一来源导出；双端共享的移动、碰撞、配置与关卡 DTO 位于纯 C# 的 `Shared/Runtime`。客户端表现资源由 YooAsset `3.0.7` 的 `GameAssets` 包管理，构建目标为 Windows 客户端、Android APK 与 Linux 专用服务端。 [Unity 版本](../Client/ProjectSettings/ProjectVersion.txt) · [Unity 依赖](../Client/Packages/manifest.json)

| 入口 | 用途 |
| --- | --- |
| `FantasyMain` | 当前主入口场景（Build Settings 首场景），由 `FantasyBootstrap` 驱动资源启动、登录、世界加载、对局与断线重连，界面为 `FPSGame.Client.Fantasy` 的 IMGUI。 [场景](../Client/Assets/Scenes/FantasyMain.unity) · [构建设置](../Client/ProjectSettings/EditorBuildSettings.asset) |
| `FantasyTest` | Fantasy 调试场景，内容与主场景相同，保留用于调试。 [场景](../Client/Assets/Scenes/FantasyTest.unity) |
| `FantasyArena` | 当前专用关卡源：包含 `Plane`、`Main Camera`、`Directional Light` 与 `EnemySpawnPoint_enemy_01`，不参与运行构建，由关卡导出器生成双端 `FantasyArena.json`。 [场景](../Client/Assets/Scenes/Levels/FantasyArena.unity) |

## 2. 总体架构

```mermaid
flowchart LR
    subgraph Client["Unity 客户端 FPSGame.Client.Fantasy"]
        Input["InputSampler / CombatInput"]
        Predict["PredictedPlayer"]
        Views["EntityViewManager / 远端视图"]
        UI["FantasyBootstrap / IMGUI 表现层"]
    end
    subgraph Server[".NET 10 服务端 Game.Server"]
        Handlers["Handlers / SessionPlayer"]
        World["WorldSimulation / PlayerState"]
        Combat["WeaponState / HitDetection"]
        AI["EnemySpawner / MeleeEnemyAI"]
        Accounts["Accounts（MySQL）"]
    end
    Shared["Shared/Runtime<br/>配置 / 移动与碰撞 / 关卡 DTO / 账号规则"]
    Proto["Tools/Protocol → 两端 Generated"]

    Input -->|"C2G_PlayerInput / C2G_Fire"| Handlers
    Handlers --> World
    World --> Combat
    World --> AI
    Handlers --> Accounts
    World -->|"G2C_Snapshot / G2C_EnemyEvent / G2C_FireResponse"| Views
    Views --> UI
    Predict --> UI
    World --> Predict
    Shared -.->|"双端同一份源码"| Client
    Shared -.->|"双端同一份源码"| Server
    Proto -.->|"Outer 协议消息"| Client
    Proto -.->|"Outer 协议消息"| Handlers
```

服务端是唯一权威：`C2G_PlayerInputRequest` 进入 `WorldSimulation` 的输入队列按 30 Hz 推进 `PlayerMotor`/`CollisionWorld`，`C2G_FireRequest` 由 `WeaponState` 与 `HitDetection` 结算后下发快照与命中结果；客户端用共享运动代码做本地预测并按快照回滚，远端玩家与敌人由快照缓冲插值。

### 客户端模块（`FPSGame.Client.Fantasy`）

| 模块 | 职责 |
| --- | --- |
| `FantasyBootstrap` | 单场景状态机（资源启动 / 资源错误 / 登录 / 世界加载 / 对局 / 断线）：启动时先完成应用级资源更新检查再显示登录界面；登录成功后从 `Resources/Levels/FantasyArena.json` 读取关卡并异步加载 `WorldAssetSet`；断线先销毁对象再释放单局句柄并显示重连覆盖层；内存中保留账号与密码用于手动重连，不写盘不打日志。 [FantasyBootstrap.cs](../Client/Assets/Scripts/Fantasy/FantasyBootstrap.cs) |
| `Config/ClientNetworkConfig`、`Net/ServerEndpointResolver` | 默认连接 `127.0.0.1:20000`；配置资产提供默认地址，Windows 包或编辑器启动参数 `-server host:port` 可覆盖，非法值记录警告并回退配置默认值。 [配置脚本](../Client/Assets/Scripts/Fantasy/Config/ClientNetworkConfig.cs) · [解析器](../Client/Assets/Scripts/Fantasy/Net/ServerEndpointResolver.cs) · [配置资产](../Client/Assets/Fantasy/Resources/ClientNetworkConfig.asset) |
| `Config/ClientResourceConfig`、`Content/ClientResourceService`、`Content/WorldAssetSet` | 内置资源配置保存包名、兼容版本和主备资源主机；`ClientResourceService` 管理 YooAsset 初始化、版本、清单、下载和重试；`WorldAssetSet` 持有单局八个显式地址的资源句柄和类型化资源。 [资源服务](../Client/Assets/Scripts/Fantasy/Content/ClientResourceService.cs) · [单局资源集合](../Client/Assets/Scripts/Fantasy/Content/WorldAssetSet.cs) |
| `Net/FantasyConnection` | 管理 Fantasy Session 生命周期与登录请求，转发快照、敌人事件与断线通知，映射登录错误文案，断线后支持复用重连并隔离旧会话回调。 [FantasyConnection.cs](../Client/Assets/Scripts/Fantasy/Net/FantasyConnection.cs) |
| `Net/InputSampler`、`PredictedPlayer` | 30 Hz 采样移动输入并发送，使用共享 `PlayerMotor`/`CollisionWorld` 做本地预测、回滚与帧间插值；死亡隐藏本地角色外观。 [InputSampler.cs](../Client/Assets/Scripts/Fantasy/Net/InputSampler.cs) · [PredictedPlayer.cs](../Client/Assets/Scripts/Fantasy/Net/PredictedPlayer.cs) |
| `Net/SnapshotBuffer`、`EntityViewManager`、`RemotePlayerView`、`RemoteEnemyView` | 维护快照缓冲与 120 ms 插值，按远端玩家/敌人创建、更新和销毁外观视图，处理敌人受击/死亡/攻击事件。 [EntityViewManager.cs](../Client/Assets/Scripts/Fantasy/Net/EntityViewManager.cs) |
| `Net/CombatInput`、`Presentation/ShotEffects` | 处理左键开火间隔、命中标记与枪口火光/命中/敌人事件表现及占位音效。 [CombatInput.cs](../Client/Assets/Scripts/Fantasy/Net/CombatInput.cs) · [ShotEffects.cs](../Client/Assets/Scripts/Fantasy/Presentation/ShotEffects.cs) |
| `Presentation/HeroVisualBinder`、`EnemyVisualBinder`、`Net/EntityViewManager` | 从单局 `WorldAssetSet` 读取角色、敌人、武器和动画资源，装配 1001 角色与 `enemy_01` 外观并驱动动画和死亡表现；表现层不直接调用 YooAsset。 [HeroVisualBinder.cs](../Client/Assets/Scripts/Fantasy/Presentation/HeroVisualBinder.cs) · [EnemyVisualBinder.cs](../Client/Assets/Scripts/Fantasy/Presentation/EnemyVisualBinder.cs) |
| `Presentation/ResourceStartupUI`、`LoginForm`、`DisconnectOverlay`、`HitMarkerUI`、`HealthHUD` | IMGUI 界面：资源初始化与下载进度、失败重试、登录表单、断线覆盖层、准星与命中标记、血量与阵亡/复活倒计时；准星精灵由 `WorldAssetSet` 注入。 [ResourceStartupUI.cs](../Client/Assets/Scripts/Fantasy/Presentation/ResourceStartupUI.cs) · [LoginForm.cs](../Client/Assets/Scripts/Fantasy/Presentation/LoginForm.cs) · [HealthHUD.cs](../Client/Assets/Scripts/Fantasy/Presentation/HealthHUD.cs) |
| `Characters`、`Level/EnemySpawnPoint` | `HeroCatalog`/`EnemyCatalog` 资产目录、外观绑定接口、动画参数脚本与角色持枪姿势；`EnemySpawnPoint` 为关卡导出器收集的敌人刷新点标记。 [HeroCatalog.cs](../Client/Assets/Scripts/Fantasy/Characters/HeroCatalog.cs) · [EnemySpawnPoint.cs](../Client/Assets/Scripts/Fantasy/Level/EnemySpawnPoint.cs) |
| `Generated` | ProtocolExport 生成的客户端 Outer 协议消息（禁止手改）。 |

主场景界面与断线重连细节见 [Fantasy 客户端主场景与界面](#fantasy-客户端主场景与界面)。

### 服务端模块（`Server/Game.Server`）

| 模块 | 职责 |
| --- | --- |
| `Program.cs`、`World/GameSceneLifecycle` | 启动 Fantasy Game Scene，创建会话、世界模拟与账号服务；以 5 ms 轮询加真实时间累计驱动精确 30 Hz 逻辑 tick 与 50 ms 快照。 [GameSceneLifecycle.cs](../Server/Game.Server/World/GameSceneLifecycle.cs) |
| `Handlers`、`Sessions/SessionPlayer` | 登录、输入、开火三个 `C2G_*` 请求处理器；`SessionPlayer` 保存会话内的 `PlayerId`/`Account`/角色编号并在断开时清理。 [C2G_LoginRequestHandler.cs](../Server/Game.Server/Handlers/C2G_LoginRequestHandler.cs) |
| `World` | `WorldSimulation` 维护在线玩家、输入队列、快照广播、死亡/3 秒复活与敌人事件；`LevelLoader`/`LevelCollision` 从 `Data/Levels/FantasyArena.json` 构建碰撞世界；`PlayerState` 保存玩家权威状态。 [WorldSimulation.cs](../Server/Game.Server/World/WorldSimulation.cs) |
| `Combat` | `WeaponState` 读取共享 `WeaponConfig` 管理弹药、冷却与换弹；`HitDetection` 按胶囊与射线结算玩家/敌人/场景命中。 [WeaponState.cs](../Server/Game.Server/Combat/WeaponState.cs) · [HitDetection.cs](../Server/Game.Server/Combat/HitDetection.cs) |
| `AI` | `EnemySpawner` 按关卡刷新点生成并轮换补充敌人（上限 5、间隔 5 秒），`MeleeEnemyAI` 实现巡逻/追击/攻击状态机，`EnemyState` 保存敌人权威状态。 [MeleeEnemyAI.cs](../Server/Game.Server/AI/MeleeEnemyAI.cs) |
| `Accounts` | 纯 C# MySQL 账号服务：`AccountService`、`PasswordHasher`（BCrypt 工作因子 12）、`LoginAttemptLimiter`、`PlayerAccountRepository`（参数化 SQL）与 `AccountServiceFactory`（读取 `FPSGAME_MYSQL`）。 [AccountService.cs](../Server/Game.Server/Accounts/AccountService.cs) |
| `Generated` | 与服务端同一次导出的 Outer/Inner 协议代码（禁止手改）。 |

### 共享模块（`Shared/Runtime`，Unity 包 `com.fpsgame.shared`）

- `Config`：`WeaponConfig`、`HeroConfig`、`EnemyConfig` 纯 C# 数值配置。
- `Level`：`LevelData`、`EnemySpawnData` 等关卡 DTO，由编辑器 `LevelCollisionExporter` 写入客户端与服务端两份 JSON。
- `Simulation`：`Vec3`、`CollisionWorld`、`PlayerMotor`，双端使用同一份移动与碰撞规则。
- `AI`：`EnemyStateType`、`EnemyEventType` 枚举。
- `Auth`：`AccountRules` 账号与密码输入规则。
- `GameConstants`：逻辑帧率、快照间隔、玩家胶囊尺寸等共享常量。

### 客户端资源热更新

- YooAsset `3.0.7` 只创建一个 `GameAssets` 资源包；Collector 收集 `Client/Assets/GameAssets`，通过 `GameAssetAddressRule` 只给八个入口配置业务地址。
- `ClientResourceService` 在启动阶段管理 `EditorSimulateMode` / `HostPlayMode`、版本请求、清单、下载、进度和重试；`GameAssets` 在断线和重连之间保持初始化。
- `WorldAssetSet` 在单局加载时保存八个 `AssetHandle` 和类型化资源，世界对象销毁后再释放句柄。
- 资源构建由 `GameResourceBuild` 统一驱动：Windows 与 Android 分别构建，内置副本进入 `Client/Assets/StreamingAssets/yoo`，远端产物进入 `Build/ResourceCDN`。

## 3. 目录与代码入口

| 目录 | 内容 |
| --- | --- |
| `Client/Assets/Scripts/Fantasy` | Fantasy 客户端主链路（`FPSGame.Client.Fantasy`）：`FantasyBootstrap` 状态流转、`Content` 资源服务与单局句柄、`Net` 连接/预测/远端视图、`Presentation` 外观与 IMGUI 界面、`Characters` 目录与动画、`Level` 刷新点标记、`Generated` 协议代码 |
| `Client/Assets/Editor` | Windows/Android APK 出包面板与构建执行（`Build/`）、YooAsset 资源构建（`GameResourceBuild`）、Collector 地址规则与关卡碰撞导出（`LevelCollisionExporter`） |
| `Server/Game.Server` | 纯 C# Fantasy 服务端：`World` 模拟、`Combat` 战斗、`AI` 敌人、`Accounts` MySQL 账号、`Handlers` 协议处理器、`Generated` 协议代码 |
| `Shared/Runtime` | 双端共享纯 C# 代码：配置、碰撞/移动模拟、关卡 DTO、账号规则与敌人枚举 |
| `Client/Assets/GameAssets`、`Client/Assets/Settings/YooAsset` | YooAsset 管理的角色、敌人、武器、动画、特效、材质和 UI 资源及 Collector 配置；八个显式入口由 `GameAssetAddressRule` 固定映射 |
| `Client/Assets/Fantasy/Resources`、`Client/Assets/Resources` | 内置 `ClientNetworkConfig.asset` 与 `ClientResourceConfig.asset`；`Resources/Levels/FantasyArena.json`；`Resources/Configs`、`Resources/UI` 保留目录 |
| `Client/Assets/Resources/Levels`、`Server/Game.Server/Data/Levels` | 两端的 `FantasyArena.json` 当前关卡数据（由 `LevelCollisionExporter` 从 `FantasyArena` 导出） |
| `Client/Assets/StreamingAssets/yoo` | YooAsset 内置资源副本（生成目录，gitignore，不提交） |
| `Client/Assets/Scenes`、`ProjectSettings`、`Packages` | 场景、构建设置和 Unity 包依赖 |
| `Tools/Protocol`、`Tools/deploy` | 协议源与导出脚本、.NET 服务端发布与部署脚本 |

### Fantasy 客户端主场景与界面

`FantasyMain` 由 `FantasyBootstrap` 在单场景内维护资源启动、资源错误、登录、世界加载、对局与断线状态：启动阶段先由 `ResourceStartupUI` 展示资源初始化、版本检查、清单加载和下载进度，失败时显示重试，资源就绪后才显示 `LoginForm`；登录成功后读取 `Resources/Levels/FantasyArena.json` 并加载 `WorldAssetSet`，由注入的准星精灵驱动 `HitMarkerUI`，由 `HealthHUD` 绘制血量与阵亡/复活倒计时；断线时先销毁世界对象再释放单局句柄并显示 `DisconnectOverlay`。登录成功后的账号密码仅在内存保留用于手动重连，不写盘、不打日志。界面全部由 `FPSGame.Client.Fantasy` 的 IMGUI 类绘制。 [FantasyBootstrap.cs](../Client/Assets/Scripts/Fantasy/FantasyBootstrap.cs) · [ResourceStartupUI.cs](../Client/Assets/Scripts/Fantasy/Presentation/ResourceStartupUI.cs) · [LoginForm.cs](../Client/Assets/Scripts/Fantasy/Presentation/LoginForm.cs) · [DisconnectOverlay.cs](../Client/Assets/Scripts/Fantasy/Presentation/DisconnectOverlay.cs) · [HitMarkerUI.cs](../Client/Assets/Scripts/Fantasy/Presentation/HitMarkerUI.cs) · [HealthHUD.cs](../Client/Assets/Scripts/Fantasy/Presentation/HealthHUD.cs)

### 常见改动入口

| 改动 | 从哪里开始 |
| --- | --- |
| 增加角色外观 | 在 `HeroCatalog` 配置角色 ID、外观和 Avatar，并核对 `HeroConfig` 的 `HeroId`/`PrefabAddress`。 [角色目录](../Client/Assets/GameAssets/Heros/HeroCatalog.asset) · [HeroConfig.cs](../Shared/Runtime/Config/HeroConfig.cs) |
| 增加敌人类型 | 在 `EnemyCatalog` 添加 `enemyId`、视觉和 Avatar，在 `EnemyConfig` 添加数值，并在关卡源 `FantasyArena` 放置 `EnemySpawnPoint`。 [敌人目录](../Client/Assets/GameAssets/Enemys/EnemyCatalog.asset) · [EnemyConfig.cs](../Shared/Runtime/Config/EnemyConfig.cs) |
| 调整移动、转向或相机 | 修改 `Shared/Runtime/Simulation/PlayerMotor.cs` 与 `Client/Assets/Scripts/Fantasy/Net/PredictedPlayer.cs`；相机偏移与俯仰在 `FantasyBootstrap.cs`。 [PlayerMotor.cs](../Shared/Runtime/Simulation/PlayerMotor.cs) |
| 调整武器伤害和开火间隔 | 修改 `Shared/Runtime/Config/WeaponConfig.cs`，服务端 `WeaponState`/`HitDetection` 与客户端表现读取同一配置。 [WeaponConfig.cs](../Shared/Runtime/Config/WeaponConfig.cs) |
| 调整登录规则 | 修改 `Shared/Runtime/Auth/AccountRules.cs`，确认服务端 `AccountService` 与客户端 `LoginForm` 提示一致。 [AccountRules.cs](../Shared/Runtime/Auth/AccountRules.cs) |
| 配置数据库连接串 | 设置环境变量 `FPSGAME_MYSQL`，由服务端 `AccountServiceFactory` 读取；不把凭据写入仓库。 [AccountServiceFactory.cs](../Server/Game.Server/Accounts/AccountServiceFactory.cs) |
| 切换服务端地址 | 默认取 `Fantasy/Resources/ClientNetworkConfig.asset`；启动 Windows 包时追加 `-server host:port` 可临时覆盖，无需修改代码或重新出包。 [ClientNetworkConfig.asset](../Client/Assets/Fantasy/Resources/ClientNetworkConfig.asset) · [ServerEndpointResolver.cs](../Client/Assets/Scripts/Fantasy/Net/ServerEndpointResolver.cs) |
| 修改热更新资源或地址 | 将表现资源放入 `Client/Assets/GameAssets`，在 `GameAssetAddressRule` 中只维护八个直接入口；资源配置在 `ClientResourceConfig.asset`，地址变化需同步资源服务与构建校验。 [GameAssetAddresses.cs](../Client/Assets/Scripts/Fantasy/Content/GameAssetAddresses.cs) · [GameAssetAddressRule.cs](../Client/Assets/Editor/Content/GameAssetAddressRule.cs) |
| 修改协议 | 改 `Tools/Protocol/NetworkProtocol/Outer/*.proto` 后运行 `Tools/Protocol/export.ps1`，不要手改两端 `Generated/`。 [协议导出](../Tools/Protocol/export.ps1) |
| Windows 客户端出包 | Unity 菜单 `Tools > Multiplayer-TPS`（面板快捷键 `Ctrl+Shift+B`），先构建 Windows 资源，再输出 `Client/Build/WindowsClient`。 [出包面板](../Client/Assets/Editor/Build/FPSGameBuildWindow.cs) |
| Android APK 出包 | Unity 菜单 `Tools > Multiplayer-TPS > 打包客户端 (Android APK)`，先构建 Android 资源，再输出 `Client/Build/AndroidClient/Multiplayer-TPS.apk`；当前不生成 AAB。 [出包面板](../Client/Assets/Editor/Build/FPSGameBuildWindow.cs) |
| Linux 服务端发布 | 运行 `Tools/deploy/publish-server.ps1`，输出 `Build/ServerLinux/` 与 `Build/ServerLinux.tar.gz`。 [服务端发布](../Tools/deploy/README.md) |

### 常量放置约定

常量按领域归属，不使用全局 `Const.cs`：

| 类型 | 放置方式 | 现有示例 |
| --- | --- | --- |
| 单个类内部使用的实现常量 | 留在类内 `private const` | `LoginForm.PanelWidth`、`FantasyBootstrap.LevelSceneName` |
| 领域内共享的常量 | 放在拥有者类上 | `FantasyConnection` 的连接/错误处理常量、`GameAssetAddresses.CrosshairSprite` |
| 跨功能共享且双端复用 | 放到 `Shared/Runtime/<Domain>/` | [AccountRules.cs](../Shared/Runtime/Auth/AccountRules.cs)、[WeaponConfig.cs](../Shared/Runtime/Config/WeaponConfig.cs)、[EnemyConfig.cs](../Shared/Runtime/Config/EnemyConfig.cs) |
| 策划可调数值 | `Shared/Runtime/Config` 静态配置或 ScriptableObject | [HeroConfig.cs](../Shared/Runtime/Config/HeroConfig.cs)、[HeroCatalog.cs](../Client/Assets/Scripts/Fantasy/Characters/HeroCatalog.cs) |
| 业务结果等枚举 | 跟随领域类型 | [LoginResult.cs](../Server/Game.Server/Accounts/LoginResult.cs)、[CreateAccountResult.cs](../Server/Game.Server/Accounts/CreateAccountResult.cs)、[EnemyStateType.cs](../Shared/Runtime/AI/EnemyStateType.cs) |

共享常量按领域分文件，类名使用具体领域名称，不使用 `Const`。只有出现第二个使用方才抽取；跨程序集共享的值优先使用 `static readonly`，避免 `const` 内联。

## 4. 构建与验证

- **本地运行** · 在 Unity 中打开主场景 `FantasyMain`，编辑器使用 YooAsset 模拟模式，资源检查完成后显示登录界面；通过登录面板连接本地 Fantasy 服务端（默认 `127.0.0.1:20000`；双击根目录 `server.bat`，需要环境变量 `FPSGAME_MYSQL`）。`FantasyTest` 为同内容调试场景；`FantasyArena` 是专用关卡源且不参与构建。
- **连接部署服务器** · 编辑或修改 `Client/Assets/Fantasy/Resources/ClientNetworkConfig.asset` 可改变默认地址；已有 Windows 包可直接运行 `Multiplayer-TPS.exe -server <host>:20000` 覆盖本次连接地址，首次登录与重连复用同一解析结果。
- **账号登录配置** · 服务端只读环境变量 `FPSGAME_MYSQL`（连接串格式见 [Tools/deploy/README.md](../Tools/deploy/README.md)）；缺失时服务端保持运行，登录返回“服务暂不可用”。
- **热更新资源构建** · `Tools > Multiplayer-TPS` 可只构建 Windows 或 Android 的 `GameAssets` 资源；内置副本写入 `Client/Assets/StreamingAssets/yoo/`，远端发布到 `Build/ResourceCDN/Windows64/dev` 或 `Build/ResourceCDN/Android/0.1`。 [资源构建器](../Client/Assets/Editor/Build/GameResourceBuild.cs) · [Collector 配置](../Client/Assets/Settings/YooAsset/BundleCollectorSetting.asset)
- **关卡导出** · Unity 菜单 `Tools/Fantasy/Export Level Collision` 导出当前场景（批处理打开 `FantasyArena`）并同时写入客户端与服务端 JSON。 [导出器](../Client/Assets/Editor/LevelCollisionExporter.cs)
- **Windows / Android 客户端出包** · `Tools > Multiplayer-TPS` 提供 Windows 客户端和 Android APK 出包，均先构建同平台资源；构建场景取自 Build Settings（`FantasyMain`、`FantasyTest`），Windows 输出位于 `Client/Build/WindowsClient/`，Android APK 输出位于 `Client/Build/AndroidClient/Multiplayer-TPS.apk`。Android 当前不生成 AAB。 [出包面板](../Client/Assets/Editor/Build/FPSGameBuildWindow.cs) · [出包实现](../Client/Assets/Editor/Build/FPSGameBuild.cs) · [出包流程](Skills/build-and-release.md)
- **Linux 服务端发布** · 运行 `Tools/deploy/publish-server.ps1` 生成 linux-x64 Release 自包含目录与压缩包，服务器部署与回滚见 [Tools/deploy/README.md](../Tools/deploy/README.md)。
- **验证口径** · 客户端以 Unity Console 无 `error CS`、资源就绪日志和未处理异常，`FantasyMain` 可正常进入登录流程为准；服务端以 `dotnet build Server/Game.Server` 与启动日志 `Startup Complete` 为准。详见 [验证与测试](agent/verification-and-testing.md)。
