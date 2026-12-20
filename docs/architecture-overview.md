# FPSGame-Y1 项目架构与模块介绍

## 1. 项目概览

FPSGame-Y1 是使用 Unity 6（`6000.3.6f1`）和 C# 开发的多人联机游戏项目。Mirror 提供网络对象、所有权和状态同步，加密 KCP（`EncryptionTransport`）负责传输，Animation Rigging 用于角色持握姿势，AssetBundle 用于加载角色、武器与敌人外观。 [Unity 版本](../Client/ProjectSettings/ProjectVersion.txt) · [Unity 依赖](../Client/Packages/manifest.json)

| 入口 | 用途 |
| --- | --- |
| `FantasyMain` | 当前主入口场景（构建首场景），Fantasy 链路的登录、对局与断线重连：挂 `FantasyBootstrap`、主相机与平行光，界面由 IMGUI 实现。 [场景](../Client/Assets/Scenes/FantasyMain.unity) · [构建设置](../Client/ProjectSettings/EditorBuildSettings.asset) |
| `FantasyTest` | Fantasy 调试场景，内容与主场景相同，保留用于调试。 [场景](../Client/Assets/Scenes/FantasyTest.unity) |
| `TestScene` | 旧 Mirror 链路场景（构建中禁用，迁移期用于回滚），包含 `CharacterNetworkManager`、`AccountAuthenticator`、`EncryptionTransport`（Inner 为 `KcpTransport`）、`CharacterFactory`、登录界面 `LoginPanel`、`NetworkManagerHUD` 和场景相机。 [场景](../Client/Assets/Scenes/TestScene.unity) |
| `ResTestDemo` | 在编辑器中验证资源相关功能的辅助场景。 [场景](../Client/Assets/Scenes/ResTestDemo.unity) |

## 2. 总体架构

### 客户端与服务端

```mermaid
flowchart LR
    Client["Windows 客户端<br/>本地输入、相机、角色表现"]
    Server["Linux Dedicated Server<br/>玩家生成、开火判定、生命值"]
    ClientAssets["客户端本地资源<br/>Resources 和 AssetBundle"]
    ServerAssets["服务端本地资源<br/>Resources 和 AssetBundle"]

    Client <-->|Mirror / 加密 KCP| Server
    Client -->|加载| ClientAssets
    Server -->|加载| ServerAssets
```

编辑器中的 Host 在同一进程运行服务端和本地客户端，两侧共用服务端生成的角色实例。独立客户端从自己的本地资源装配角色外观。 [角色生成与运行时组装](character-runtime-assembly.md)

客户端在连接握手阶段提交账号凭据；`AccountAuthenticator` 校验成功后才放行，未认证连接不会进入玩家生成流程。 [认证器](../Client/Assets/Scripts/Net/Auth/AccountAuthenticator.cs)

### 网络所有权与状态同步

| 状态或操作 | 驱动端 | 同步方式 |
| --- | --- | --- |
| 角色 ID | 服务端在生成玩家前设定 `roleId` | `NetworkHeroAppearance` 的 `SyncVar` 随玩家状态同步给客户端。 [组件](../Client/Assets/Scripts/Net/Player/NetworkHeroAppearance.cs) |
| 登录与账号身份 | 客户端提交账号凭据，服务端校验 | `AccountAuthenticator` 在连接握手阶段处理登录/注册消息；登录成功后写入 `conn.authenticationData` 并 `ServerAccept`，未认证连接不会生成玩家。 [认证器](../Client/Assets/Scripts/Net/Auth/AccountAuthenticator.cs) |
| 敌人 ID | 服务端在生成敌人前设定 `enemyId` | `ClientEnemySpawner` 的 `SyncVar` 随生成消息同步给客户端。 [组件](../Client/Assets/Scripts/Client/AI/ClientEnemySpawner.cs) |
| 位置与旋转 | 拥有角色的客户端运行 `MoveComp` | `NetworkTransformHybrid` 配置为 `ClientToServer`，由服务端向其他客户端转发。 [移动组件](../Client/Assets/Scripts/Net/Player/MoveComp.cs) · [Player 预制体](../Client/Assets/Resources/Prefabs/Player.prefab) |
| 动画 | 拥有角色的客户端驱动动画参数与开火触发器 | `NetworkAnimator` 配置为 `ClientToServer`，同步动画参数和触发器。 [角色控制器](../Client/Assets/Scripts/Net/Player/Controller_1001.cs) · [动画组件](../Client/Assets/Scripts/Shared/Characters/AnimCompBase.cs) · [Player 预制体](../Client/Assets/Resources/Prefabs/Player.prefab) |
| 开火与伤害 | `ClientWeapon` 采集点击时的角色偏航，`ServerWeapon` 在帧末重建枪口路径并结算伤害 | `WeaponController` 通过 `CmdFire` 接收请求，通过 `RpcPlayShotEffects` 广播确认结果，并生成沿同步路径推进的网络子弹。 [武器控制器](../Client/Assets/Scripts/Net/Combat/WeaponController.cs) · [子弹](../Client/Assets/Scripts/Net/Combat/Bullet.cs) |
| 生命值 | 服务端初始化和修改 | `PlayerHealth.health` 通过 `SyncVar` 同步，变化时触发 `HealthChanged`。 [生命值组件](../Client/Assets/Scripts/Net/Player/PlayerHealth.cs) |
| 相机与左手 IK | 相机由本地拥有者控制，左手 IK 由各端根据动画状态计算 | 相机位姿与 IK 目标由本端组件更新。 [相机组件](../Client/Assets/Scripts/Net/Player/CameraComp.cs) · [角色控制器](../Client/Assets/Scripts/Net/Player/Controller_1001.cs) |

### 模块依赖

箭头表示调用或引用。

```mermaid
flowchart LR
    Net["CharacterNetworkManager"]
    Appearance["NetworkHeroAppearance"]
    Spawner["ServerPlayerSpawner"]
    ClientAssembly["ClientCharacterAssembly"]
    Factory["CharacterFactory"]
    Bundles["AssetBundleManager"]
    Catalog["HeroCatalog"]
    Player["Player 根组件"]
    Combat["WeaponController"]
    ClientWeapon["ClientWeapon"]
    ServerWeapon["ServerWeapon"]
    Health["PlayerHealth"]
    EnemySpawner["ServerEnemySpawner"]
    EnemyFactory["EnemyFactory"]
    EnemyCatalog["EnemyCatalog"]
    ClientEnemySpawner["ClientEnemySpawner"]
    Auth["AccountAuthenticator"]
    AccountService["AccountService"]
    AccountRepo["PlayerAccountRepository"]
    LoginUI["LoginPanel"]

    Net -->|分配认证入口| Auth
    Auth -->|校验登录/注册| AccountService
    AccountService -->|读写账号| AccountRepo
    LoginUI -->|提交凭据| Auth
    Net -->|转交生成请求| Spawner
    Spawner -->|装配玩家| Factory
    Appearance -->|同步角色 ID| ClientAssembly
    ClientAssembly -->|装配外观| Factory
    Factory -->|加载资源| Bundles
    Factory -->|查找角色定义| Catalog
    Factory -->|设置动画与 Rig 引用| Player
    Factory -->|设置武器引用| Combat
    Combat -->|采集输入与播放反馈| ClientWeapon
    Combat -->|校验请求与取得结算结果| ServerWeapon
    ServerWeapon -->|应用伤害| Health
    Net -->|启动生成| EnemySpawner
    EnemySpawner -->|装配敌人| EnemyFactory
    EnemyFactory -->|加载资源| Bundles
    EnemyFactory -->|查找敌人定义| EnemyCatalog
    ClientEnemySpawner -->|按同步 ID 触发装配| EnemyFactory
```

## 3. 核心模块

### 网络管理

`CharacterNetworkManager` 扩展 Mirror 的 `NetworkManager`，加载玩家根预制体，将添加玩家请求交给 `ServerPlayerSpawner`，并把装配好的玩家交给 Mirror 绑定连接和分配所有权；同时持有敌人装配会话，在服务端启动时交给 `ServerEnemySpawner` 生成敌人。`ClientSession` 管理客户端会话和特效预载。`NetworkAddressConfig` 按命令行参数、环境变量、持久化配置文件的顺序查找地址覆盖，最后回退到场景配置。端口由场景上的 `KcpTransport` 配置。 [CharacterNetworkManager.cs](../Client/Assets/Scripts/Net/Session/CharacterNetworkManager.cs) · [NetworkAddressConfig.cs](../Client/Assets/Scripts/Net/Session/NetworkAddressConfig.cs)

### 账号与登录

`AccountAuthenticator` 挂在 `NetworkManager` 上，在连接握手阶段等待登录/注册消息；登录成功后 `ServerAccept` 放行连接并把 `PlayerAccount` 写入 `conn.authenticationData`，注册成功则不认证连接，由客户端自动发起登录。服务端启动时由 `DatabaseConnectionConfig` 提供连接串，`AccountService` 通过 `PlayerAccountRepository` 读写 `player_account`，用 `PasswordHasher`（BCrypt）校验密码，并用 `LoginAttemptLimiter` 记录用户名失败窗口；单连接连续失败 5 次后延迟断开，未认证连接 120 秒超时。客户端 `LoginPanel` 管理登录/注册输入、状态提示与断线恢复。 [AccountAuthenticator.cs](../Client/Assets/Scripts/Net/Auth/AccountAuthenticator.cs) · [AccountService.cs](../Client/Assets/Scripts/Server/Accounts/AccountService.cs) · [PasswordHasher.cs](../Client/Assets/Scripts/Server/Accounts/PasswordHasher.cs) · [LoginAttemptLimiter.cs](../Client/Assets/Scripts/Server/Accounts/LoginAttemptLimiter.cs) · [LoginPanel.cs](../Client/Assets/Scripts/Client/UI/LoginPanel.cs)

连接使用 `EncryptionTransport`（AES256-GCM，Inner 为 `KcpTransport`）；服务端从 `/etc/fpsgame/server-keys.json` 加载密钥对，客户端按公钥指纹列表校验服务端。密钥文件放在部署版本目录之外，轮换密钥需要重新出客户端。 [EncryptionTransport.cs](../Client/Assets/Mirror/Transports/Encryption/EncryptionTransport.cs) · [部署说明](../Tools/deploy/README.md)

### 角色生成与外观组装

`Player.prefab` 提供网络身份和通用玩法组件。`CharacterFactory` 通过 `HeroCatalog` 查找角色外观和 Avatar，通过 `HeroVisualBinding` 与 `WeaponVisualBinding` 获取武器挂点和左手 IK 引用。当前联机入口使用 `hero_01` 和共用的 `weapon_01_prefab`。`NetworkHeroAppearance` 保存同步的角色 ID，并将角色 ID 交给 `ClientCharacterAssembly`。 [CharacterFactory.cs](../Client/Assets/Scripts/Shared/Characters/CharacterFactory.cs) · [HeroCatalog.asset](../Client/Assets/GameAssets/Heros/HeroCatalog.asset) · [角色生成与运行时组装](character-runtime-assembly.md)

### 敌人生成与外观组装

敌人网络根预制体留在 `Resources/Prefabs` 并注册到场景 `spawnPrefabs`。服务端启动时 `ServerEnemySpawner` 读取场景中的 `EnemySpawnPoint`，按标记位姿实例化根对象，`EnemyFactory` 从 `enemys` 包读取 `EnemyCatalog`，为根节点装配 Avatar 与视觉预制体后重绑定动画，写入 `enemyId` 再 `NetworkServer.Spawn`；之后每 5 秒在存活敌人不足 5 个时补充一个。纯客户端由 `ClientEnemySpawner` 按同步的 `enemyId` 走同一装配流程，装配失败只记录错误。 [EnemyFactory.cs](../Client/Assets/Scripts/Shared/Enemies/EnemyFactory.cs) · [EnemyCatalog.asset](../Client/Assets/GameAssets/Enemys/EnemyCatalog.asset) · [敌人生成入口](../Client/Assets/Scripts/Server/AI/ServerEnemySpawner.cs)

### 玩家控制与表现

| 组件 | 职责 |
| --- | --- |
| `MoveComp` 与 `ClientMovement` | `MoveComp` 在本地拥有者上调用移动更新。`ClientMovement` 根据按键切换 Idle、Walk、Run 档位，将鼠标光标投影到枪口高度的水平面，结合枪管方向和枪口偏移求朝向，再沿当帧朝向应用前后位移。无枪口时使用角色脚下的平面。 [MoveComp](../Client/Assets/Scripts/Net/Player/MoveComp.cs) · [ClientMovement](../Client/Assets/Scripts/Client/Player/ClientMovement.cs) |
| `Controller_1001` 与 `CharacterGripPose` | 本地拥有者提交步态参数 `Speed` 和奔跑标记 `IsRunning`，其他端读取同步的奔跑标记。各端根据该标记更新左手 IK，客户端在采集开火输入时用它拦截前跑和后跑期间的开火。 [角色控制器](../Client/Assets/Scripts/Net/Player/Controller_1001.cs) · [客户端武器](../Client/Assets/Scripts/Client/Combat/ClientWeapon.cs) |
| `AnimComp_1001` / `AnimCompBase` | 为根节点上的 Animator 设置 `Speed`、`IsRunning` 和 `Shoot` 参数。 [动画基类](../Client/Assets/Scripts/Shared/Characters/AnimCompBase.cs) · [Player.controller](../Client/Assets/GameAssets/Animations/PlayerAnims/Player.controller) |
| `CameraComp` 与 `ClientCamera` | 为本地拥有者驱动场景中的 `Main Camera`，从固定视角跟随角色。 [脚本](../Client/Assets/Scripts/Net/Player/CameraComp.cs) |

鼠标控制角色朝向，角色可以边移动边转向。W 向前走，W + 左 Shift 向前跑，S 向后走，S + 左 Shift 向后跑。后退沿角色当帧水平朝向的反方向移动。W 和 S 同时按下或均未按下时进入 Idle，可以原地转身。 [客户端移动](../Client/Assets/Scripts/Client/Player/ClientMovement.cs)

### 武器与生命值

枪随角色根节点水平转动，持枪俯仰由动画提供。`ClientWeapon` 管理本地开火间隔并播放即时开火动画。`ServerWeapon` 按点击偏航重建枪口位姿，用 `ShotCollision` 检查枪口重叠和射程内最近的碰撞。场景碰撞会阻断射击，玩家命中通过 `PlayerHealth` 扣血。`WeaponController` 用同一份服务端结果生成 `Bullet` 并通知客户端播放特效。`WeaponStats` 提供伤害、开火间隔和射程的默认配置。 [客户端开火](../Client/Assets/Scripts/Client/Combat/ClientWeapon.cs) · [服务端结算](../Client/Assets/Scripts/Server/Combat/ServerWeapon.cs) · [碰撞查询](../Client/Assets/Scripts/Server/Combat/ShotCollision.cs) · [武器参数](../Client/Assets/Scripts/Shared/Config/WeaponStats.cs) · [生命值](../Client/Assets/Scripts/Net/Player/PlayerHealth.cs)

### 事件中心

`EventCenter` 在进程内按事件类型分发只读载荷，用来连接没有直接引用关系的模块：登录面板订阅登录结果，HUD 订阅本地玩家出现/离开，刷怪器订阅敌人死亡。事件只描述已发生的事实，不承担命令、回放或跨机器同步；Host 上同一事实只由服务端视图发布一次。 [事件中心](event-center.md) · [EventCenter.cs](../Client/Assets/Scripts/Shared/Events/EventCenter.cs) · [事件载荷](../Client/Assets/Scripts/Shared/Events/GameEvents.cs)

### 资源管理

- **Resources** · `Player.prefab`、`enemy_01.prefab` 和 `Bullet.prefab` 是网络对象的基础资源。`CharacterNetworkManager` 在运行时加载玩家预制体，敌人根预制体与子弹预制体在场景的 `spawnPrefabs` 中注册。 [Player 预制体](../Client/Assets/Resources/Prefabs/Player.prefab) · [敌人根预制体](../Client/Assets/Resources/Prefabs/enemy_01.prefab) · [Bullet 预制体](../Client/Assets/Resources/Prefabs/Bullet.prefab) · [场景配置](../Client/Assets/Scenes/TestScene.unity)
- **AssetBundle** · `heros` 包提供角色目录与外观，`weapons` 包提供共用武器外观，`enemys` 包提供敌人目录、视觉模型、材质与 Avatar；敌人视觉内嵌套的武器使 `enemys` 依赖 `weapons`。`CharacterFactory` 与 `EnemyFactory` 按会话共享加载任务，网络端停止时释放包引用。`AssetBundleManager` 管理本地包加载、依赖、缓存和引用计数。 [资源管理器](../Client/Assets/Scripts/Shared/Assets/AssetBundleManager.cs) [CharacterFactory.cs](../Client/Assets/Scripts/Shared/Characters/CharacterFactory.cs) · [EnemyFactory.cs](../Client/Assets/Scripts/Shared/Enemies/EnemyFactory.cs) · [AB包管理器](asset-bundle-manager.md)

### 数据库访问层（服务端）

`PlayerAccountRepository` 通过 Dapper 读写 `player_account` 表：按用户名查询账号，插入账号；用户名唯一键冲突返回 `DuplicateUsername`，其他存储故障继续向上抛出。查询列使用 `password_hash AS PasswordHash`、`created_at AS CreatedAt` 别名匹配实体属性。`MySqlConnectionFactory` 按调用方传入的连接串打开连接，连接池由 MySqlConnector 管理。该层只负责存取与失败分类；密码哈希、登录编排与限流位于 `Server/Accounts`，连接串由 `DatabaseConnectionConfig` 提供，登录入口是 `AccountAuthenticator`。 [PlayerAccountRepository.cs](../Client/Assets/Scripts/Server/Database/PlayerAccountRepository.cs) · [MySqlConnectionFactory.cs](../Client/Assets/Scripts/Server/Database/MySqlConnectionFactory.cs) · [DatabaseConnectionConfig.cs](../Client/Assets/Scripts/Server/Database/DatabaseConnectionConfig.cs) · [AccountService.cs](../Client/Assets/Scripts/Server/Accounts/AccountService.cs) · [PlayerAccount.cs](../Client/Assets/Scripts/Server/Database/PlayerAccount.cs)

## 4. 目录与代码入口

### 目录导航

| 目录 | 内容 |
| --- | --- |
| `Client/Assets/Scripts/Fantasy` | Fantasy 客户端主链路（`FPSGame.Client.Fantasy`）：`FantasyBootstrap` 场景状态流转、`Net` 连接/预测/远端视图、`Presentation` 外观与 IMGUI 界面、`Generated` 协议代码 |
| `Server/Game.Server` | 纯 C# Fantasy 服务端：`World` 模拟、`Combat` 战斗、`AI` 敌人、`Accounts` MySQL 账号、`Handlers` 协议处理器与 `Generated` 协议代码 |
| `Shared/Runtime` | 双端共享纯 C# 代码：配置、碰撞/移动模拟、关卡 DTO、账号规则与敌人枚举 |
| `Client/Assets/Scripts/Net` | Mirror 会话入口、所有权和角色状态接入、账号认证消息与 `AccountAuthenticator`、开火消息与网络子弹 |
| `Client/Assets/Scripts/Client` | 客户端会话、登录界面、外观装配、敌人生成、移动、瞄准、相机、HUD 与射击表现 |
| `Client/Assets/Scripts/Server` | 服务端玩家生成、账号服务与登录限流、敌人出生点与生成、开火校验、碰撞和伤害结算 |
| `Client/Assets/Scripts/Server/Database` | 服务端 MySQL 账号访问层、连接串配置：账号实体、连接工厂、账号仓储与 `DatabaseConnectionConfig` |
| `Client/Assets/Scripts/GamePlay/FSM` | 有限状态机接口、状态控制器和玩家的 Idle、Walk、Run 档位。各状态选择水平速度，客户端移动流程应用前后方向并驱动移动。 |
| `Client/Assets/Scripts/Shared/Characters` | 共用角色目录、角色装配、动画和持枪姿势 |
| `Client/Assets/Scripts/Shared/Enemies` | 敌人目录与 AB 装配工厂 |
| `Client/Assets/Scripts/Shared/Events` | 双端共用的事件总线与只读事件载荷 |
| `Client/Assets/Scripts/Shared/Assets` | 两端共用的 AssetBundle 加载、缓存和释放 |
| `Client/Assets/Scripts/Shared/Auth` | 双端共用的账号输入规则 `AccountRules` |
| `Client/Assets/Scripts/Shared/Config` | 玩法配置，目前提供 `WeaponStats` |
| `Client/Assets/GameAssets`、`Client/Assets/Resources` | 项目模型、动画、外观资源以及 `Resources` 直接加载的预制体 |
| `Client/Assets/Scenes`、`ProjectSettings`、`Packages` | 场景、构建设置和 Unity 包依赖 |
| `Client/Assets/Mirror` | 仓库内置的 Mirror 源码、传输和示例 |
| `Client/Assets/Editor/Build`、`Tools/deploy` | Unity 构建面板、出包执行、场景地址配置与部署脚本 |

### Fantasy 客户端主场景与界面

`FantasyMain` 由 `FantasyBootstrap` 在单场景内维护「登录 / 对局 / 断线」三态：登录前由 `LoginForm` 显示对齐现有登录面板的 IMGUI 表单；登录成功后加载 `StreamingAssets/Levels/TestScene.json` 进入对局，由 `HitMarkerUI`（优先 `Resources/Icon/crosshair-022` 精灵，缺失时回退程序绘制）与 `HealthHUD`（血量及屏幕中央阵亡/复活倒计时）绘制界面；断线时清理世界并显示 `DisconnectOverlay`，提供「重连」与「返回登录」，登录成功后的账号密码仅在内存保留用于手动重连，不写盘、不打日志。界面全部由 `FPSGame.Client.Fantasy` 的 IMGUI 类绘制，不依赖 `Assembly-CSharp` 的 `LoginPanel`/`PanelRunTimeBattle` 或 Mirror。 [FantasyBootstrap.cs](../Client/Assets/Scripts/Fantasy/FantasyBootstrap.cs) · [LoginForm.cs](../Client/Assets/Scripts/Fantasy/Presentation/LoginForm.cs) · [DisconnectOverlay.cs](../Client/Assets/Scripts/Fantasy/Presentation/DisconnectOverlay.cs) · [HitMarkerUI.cs](../Client/Assets/Scripts/Fantasy/Presentation/HitMarkerUI.cs) · [HealthHUD.cs](../Client/Assets/Scripts/Fantasy/Presentation/HealthHUD.cs)

### 常见改动入口

| 改动 | 从哪里开始 |
| --- | --- |
| 增加角色外观 | 在 `HeroCatalog` 配置角色 ID、外观和 Avatar。联机入口的默认角色 ID 由 `ServerPlayerSpawner` 指定。 [角色目录](../Client/Assets/GameAssets/Heros/HeroCatalog.asset) · [服务端生成](../Client/Assets/Scripts/Server/Player/ServerPlayerSpawner.cs) |
| 增加敌人类型 | 新增网络根预制体（注册 `spawnPrefabs`）与视觉资源，在 `EnemyCatalog` 添加 `enemyId`、视觉和 Avatar，再在场景放置 `EnemySpawnPoint`。 [敌人目录](../Client/Assets/GameAssets/Enemys/EnemyCatalog.asset) · [服务端生成](../Client/Assets/Scripts/Server/AI/ServerEnemySpawner.cs) |
| 调整移动、转向或相机 | 在 `Player.prefab` 的 `MoveComp` 调整走跑速度和转速，在 `CameraComp` 配置相机偏移。 [Player 预制体](../Client/Assets/Resources/Prefabs/Player.prefab) |
| 调整武器伤害和开火间隔 | 查看 `WeaponStats` 的默认值及服务端结算的使用位置。 [WeaponStats.cs](../Client/Assets/Scripts/Shared/Config/WeaponStats.cs) · [服务端结算](../Client/Assets/Scripts/Server/Combat/ServerWeapon.cs) |
| 切换服务端地址 | 启动客户端时使用 `-serverAddr`，或通过 Unity 的 `Tools > FPSGame-Y1` 菜单切换场景默认地址。 [地址配置](../Client/Assets/Scripts/Net/Session/NetworkAddressConfig.cs) · [出包工具](../Client/Assets/Editor/Build/FPSGameBuildWindow.cs) |
| 调整登录/注册规则 | 修改 `AccountRules` 的长度/字符规则，并确认 `AccountService` 与 `LoginPanel` 的提示一致。 [规则](../Client/Assets/Scripts/Shared/Auth/AccountRules.cs) · [账号服务](../Client/Assets/Scripts/Server/Accounts/AccountService.cs) |
| 调整登录失败限流 | 修改 `LoginAttemptLimiter` 的窗口、阈值与锁定时长，或 `AccountAuthenticator` 的每连接失败次数/未认证超时。 [限流](../Client/Assets/Scripts/Server/Accounts/LoginAttemptLimiter.cs) · [认证器](../Client/Assets/Scripts/Net/Auth/AccountAuthenticator.cs) |
| 配置数据库连接串或服务端密钥 | 服务端读取 `FPSGAME_DB_CONNECTION` / `db_connection.txt`；密钥文件为 `/etc/fpsgame/server-keys.json`。 [连接串](../Client/Assets/Scripts/Server/Database/DatabaseConnectionConfig.cs) · [部署说明](../Tools/deploy/README.md) |
| 接入新的跨模块通知 | 在 `GameEvents` 添加只读载荷，由拥有该状态的模块发布，消费方在 `OnEnable` 订阅、`OnDisable` 退订，并遵守发布视图规则。 [事件中心](event-center.md) |

### 常量放置约定

常量按领域归属，不使用全局 `Const.cs`：

| 类型 | 放置方式 | 现有示例 |
| --- | --- | --- |
| 单个类内部使用的实现常量 | 留在类内 `private const` | `PlayerAccountRepository.CommandTimeoutSeconds`、`AccountColumns` |
| 领域内共享的常量 | 放在拥有者类上 | `AnimCompBase` 的动画参数名、`NetworkAddressConfig` 的地址常量 |
| 跨功能共享且已有第二个使用方 | 按领域放到 `Client/Assets/Scripts/Shared/Constants/<Domain>Constants.cs`，或放在 `Shared/Auth` 等领域目录 | [AccountRules.cs](../Client/Assets/Scripts/Shared/Auth/AccountRules.cs) |
| 策划可调数值 | `[Serializable]` 配置或 ScriptableObject | [WeaponStats.cs](../Client/Assets/Scripts/Shared/Config/WeaponStats.cs) |
| 业务结果等枚举 | 跟随领域类型 | [CreateAccountResult.cs](../Client/Assets/Scripts/Server/Database/CreateAccountResult.cs)、[LoginResult.cs](../Client/Assets/Scripts/Server/Accounts/LoginResult.cs)、[RegisterResult.cs](../Client/Assets/Scripts/Server/Accounts/RegisterResult.cs) |

共享常量按领域分文件，类名使用 `AnimatorParams`、`NetworkConstants`、`AccountRules` 等具体名称，不使用 `Const`。只有出现第二个使用方才抽取；将来拆分 asmdef 时，跨程序集共享的值优先使用 `static readonly`，避免 `const` 内联。

## 5. 构建与验证

- **本地运行** · 在 Unity 中打开主场景 `FantasyMain`，通过登录面板连接本地 Fantasy 服务端（`server.bat`）；`FantasyTest` 为同内容调试场景，`TestScene`（旧 Mirror 链路）在构建中禁用、仅用于回滚；资源验证场景为 `ResTestDemo`。 [仓库开发说明](../AGENTS.md)
- **账号登录配置** · 服务端需要数据库连接串与 `/etc/fpsgame/server-keys.json`；本地可设置 `FPSGAME_DB_CONNECTION` 或写入 `Application.persistentDataPath/db_connection.txt`。缺失时服务端保持运行，登录返回“服务暂不可用”。客户端指纹随构建固定，密钥轮换需要重新出客户端。 [部署说明](../Tools/deploy/README.md)
- **AssetBundle** · Unity 菜单 `Tools > Build AssetBundles` 将包写入 `Client/Assets/StreamingAssets/PC/`。 [构建脚本](../Client/Assets/Editor/Build/BuildAssetBundles.cs)
- **客户端和服务端出包** · `Tools > FPSGame-Y1` 提供 Windows 客户端和 Linux Dedicated Server 的出包入口，输出分别位于 `Build/WindowsClient/` 和 `Build/LinuxServer/`。出包面板将平台和产物交给 `FPSGameBuild`，场景地址由 `FPSGameBuildEnvironment` 管理。 [出包工具](../Client/Assets/Editor/Build/FPSGameBuildWindow.cs) · [出包与发布流程](Skills/build-and-release.md)
