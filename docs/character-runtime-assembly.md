# 角色生成与运行时组装

当前联机场景是 `TestScene`。角色由通用的 `Player` 网络根对象、`hero_01` 的模型与骨骼、共用的 `weapon_01_prefab` 三部分组成。服务端装配完毕后生成网络玩家，独立客户端根据同步到的 `roleId` 从本地资源重建模型、武器和 IK。Host 的客户端侧共用服务端已经装配好的实例。 [场景配置](../Client/Assets/Scenes/TestScene.unity) · [角色工厂](../Client/Assets/Scripts/Shared/Characters/CharacterFactory.cs)

## 角色生成流程图

```mermaid
flowchart TD
    Startup["场景启动，CharacterNetworkManager 从 Resources 加载 Player 根预制体"]
    Request["客户端就绪，Mirror 自动发送 AddPlayerMessage"]
    Entry["OnServerAddPlayer 交给 ServerPlayerSpawner"]
    ServerBuild["CharacterFactory.CreateAsync 加载 AB 资源、实例化 Player 并装配 hero_01"]
    ServerSpawn["服务端复查连接、应用可用出生点、写入 roleId"]
    Spawn["AddPlayerForConnection 绑定连接并生成网络玩家"]
    Host["Host 客户端复用服务端实例"]
    RemoteRoot["独立客户端由 Mirror 创建 Player 根并反序列化 roleId"]
    RemoteBuild["NetworkHeroAppearance 将角色 ID 交给 ClientCharacterAssembly"]
    RemoteReady["装配成功，启用相关组件"]
    RemoteFailed["装配失败，记录错误并断开客户端"]

    Startup --> Request --> Entry --> ServerBuild --> ServerSpawn --> Spawn
    Spawn --> Host
    Spawn --> RemoteRoot --> RemoteBuild
    RemoteBuild -->|成功| RemoteReady
    RemoteBuild -->|失败| RemoteFailed
```

1. **注册玩家根预制体。** 场景的 `NetworkManager` 对象同时挂载 `CharacterNetworkManager` 和 `CharacterFactory`。`playerPrefab` 在场景里留空，由 `CharacterNetworkManager.Awake()` 通过 `Resources.Load<GameObject>("Prefabs/Player")` 填入。Mirror 在启动客户端时注册这份预制体，收到生成消息后可按 `assetId` 找到它。 [场景配置](../Client/Assets/Scenes/TestScene.unity) · [CharacterNetworkManager.cs](../Client/Assets/Scripts/Net/Session/CharacterNetworkManager.cs) · [Mirror NetworkManager.cs](../Client/Assets/Mirror/Core/NetworkManager.cs)
2. **服务端创建并生成玩家。** `autoCreatePlayer` 已开启，Mirror 在连接后或在线场景加载完成后使客户端就绪并请求添加玩家。`OnServerAddPlayer` 检查连接已有的玩家，`ServerPlayerSpawner` 为每个在途请求登记标记，然后向工厂传入玩家根预制体和默认角色 `hero_01`。装配完成后复查连接是否仍有效，有可用的 Mirror 出生点时应用其位置和旋转，否则保留实例原位姿。服务端随后把 `hero_01` 写入 `NetworkHeroAppearance.roleId`，再调用 `NetworkServer.AddPlayerForConnection` 绑定连接、设置所有权并触发网络生成。断开连接时作废请求，未登记的玩家对象由请求清理。 [服务端生成](../Client/Assets/Scripts/Server/Player/ServerPlayerSpawner.cs) [CharacterNetworkManager.cs](../Client/Assets/Scripts/Net/Session/CharacterNetworkManager.cs) · [Mirror NetworkServer.cs](../Client/Assets/Mirror/Core/NetworkServer.cs)
3. **独立客户端装配外观。** Mirror 先实例化已注册的 `Player`，再反序列化生成消息里的 `roleId` 同步变量。`NetworkHeroAppearance` 由同步 hook 或 `OnStartClient` 将角色 ID 交给 `ClientCharacterAssembly`，后者检查重复请求和迟到结果。这条路径覆盖本地玩家和客户端看到的其他玩家。Host 上的玩家实例已由服务端装配，客户端回调中的 `isServer` 检查会跳过这一步。 [客户端装配](../Client/Assets/Scripts/Client/Player/ClientCharacterAssembly.cs) [Mirror NetworkClient.cs](../Client/Assets/Mirror/Core/NetworkClient.cs) · [NetworkHeroAppearance.cs](../Client/Assets/Scripts/Net/Player/NetworkHeroAppearance.cs)

## 运行时组装

### 资源和预制体分工

| 资源 | 获取方式 | 装配前已有的内容 |
| --- | --- | --- |
| `Player.prefab` | `Resources/Prefabs/Player` | 根节点上的 `NetworkIdentity`、`NetworkTransformHybrid`、`NetworkAnimator`、`Animator`、`RigBuilder` 和玩法组件。`Animator` 已引用共用的 `Player.controller`，Avatar 和 Rig 引用留待运行时填入。 [预制体](../Client/Assets/Resources/Prefabs/Player.prefab) · [动画控制器](../Client/Assets/GameAssets/Animations/PlayerAnims/Player.controller) |
| `HeroCatalog` 和 `hero_01_prefab` | AssetBundle `heros` | 工厂从包中读取目录，按 `roleId` 查到外观预制体及模型 Avatar。外观预制体包含模型、骨骼和左手 Rig，`HeroVisualBinding` 暴露 Rig、左手约束和右手武器挂点。 [角色目录](../Client/Assets/GameAssets/Heros/HeroCatalog.asset) · [外观预制体](../Client/Assets/GameAssets/Heros/hero_01/hero_01_prefab.prefab) |
| `weapon_01_prefab` | AssetBundle `weapons` | 工厂统一使用的武器外观。`WeaponVisualBinding` 暴露左手 IK 目标、站立／行走姿势和奔跑姿势，以及可选的 `FirePoint`。 [武器预制体](../Client/Assets/GameAssets/Weapons/weapon_01/weapon_01_prefab.prefab) · [WeaponVisualBinding.cs](../Client/Assets/Scripts/Shared/Characters/WeaponVisualBinding.cs) |

`CharacterFactory` 首次创建或装配角色时并行加载 `heros` 和 `weapons`，再读取目录和武器预制体。同一会话中的多个玩家共享资源加载任务，每个玩家分别实例化自己的模型和武器。包文件由 `AssetBundleManager` 从 `Application.streamingAssetsPath/PC/` 读取，纯客户端结束或 Host、独立服务端的服务端结束时释放角色包，工厂使该会话的在途工作失效。客户端特效预载单独随 `ClientSession` 启停。 [CharacterFactory.cs](../Client/Assets/Scripts/Shared/Characters/CharacterFactory.cs) · [AB 包管理器](asset-bundle-manager.md)

### 对象层级

以下为 `hero_01` 装配后的关键节点，省略了中间骨骼和渲染节点。

```text
Player                                  根节点承载网络、玩法、Animator 和 RigBuilder
└─ hero_01_prefab                        HeroVisualBinding
   ├─ Rig
   │  ├─ LeftHandIK                     TwoBoneIKConstraint
   │  └─ LeftElbowHint
   └─ Armature
      └─ … → R_Hand
              └─ Point                  HeroVisualBinding.WeaponMount
                 └─ weapon_01_prefab    WeaponVisualBinding
                    └─ Weapon
                       ├─ LeftHandIKTarget
                       ├─ LeftHandIdleWalkPose
                       └─ LeftHandRunPose
```

### 绑定顺序

1. **补齐动画引用。** `AssembleAppearanceAsync` 校验角色目录项和根组件，把角色 Avatar 赋给根节点的 `Animator`。随后 `NetworkCharacterAssembly` 让 `NetworkAnimator` 指向同一个 `Animator` 并重新启用它，再用 `AnimComp_1001.InitializeAnimator` 初始化动画参数。 [CharacterFactory.cs](../Client/Assets/Scripts/Shared/Characters/CharacterFactory.cs) · [AnimCompBase.cs](../Client/Assets/Scripts/Shared/Characters/AnimCompBase.cs)
2. **挂载外观和武器。** 在 `Player` 下实例化角色外观，从 `HeroVisualBinding.WeaponMount` 取得右手骨骼下的 `Point`，再把武器实例化为 `Point` 的子节点。武器随右手骨骼运动。 [CharacterFactory.cs](../Client/Assets/Scripts/Shared/Characters/CharacterFactory.cs) · [HeroVisualBinding.cs](../Client/Assets/Scripts/Shared/Characters/HeroVisualBinding.cs)
3. **接通左手 IK 和武器控制器。** 外观预制体已配置左臂骨骼链和肘部提示点，约束的 `target` 在预制体中为空。工厂把它指向武器实例上的 `LeftHandIKTarget`，将角色 Rig 加入根节点的 `RigBuilder.layers`，并把 Rig、目标及两种姿势注入 `Controller_1001`。控制器把姿势交给 `CharacterGripPose`，两端以本地或同步的奔跑状态计算左手位置和 Rig 权重。工厂优先取武器的 `MuzzleVfxPoint`，缺失时取 `FirePoint`，并通过 `WeaponController.InitializeWeapon` 将枪口提供给客户端开火逻辑和服务端结算。 [CharacterFactory.cs](../Client/Assets/Scripts/Shared/Characters/CharacterFactory.cs) · [Controller_1001.cs](../Client/Assets/Scripts/Net/Player/Controller_1001.cs) · [WeaponController.cs](../Client/Assets/Scripts/Net/Combat/WeaponController.cs)
4. **重绑并完成装配。** 等模型、骨骼和约束引用就位后，依次执行 `Animator.Rebind()` 和 `RigBuilder.Build()`，再记录已装配的角色 ID。独立客户端等待期间禁用 `MoveComp`、`AnimComp_1001`、`Controller_1001`、`WeaponController` 和 `CameraComp`，装配成功且 ID 一致时重新启用。装配失败会记录错误并断开该客户端。 [CharacterFactory.cs](../Client/Assets/Scripts/Shared/Characters/CharacterFactory.cs) · [NetworkHeroAppearance.cs](../Client/Assets/Scripts/Net/Player/NetworkHeroAppearance.cs)
