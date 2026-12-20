# 敌人系统设计

当前敌人由服务端在启动时按场景出生点运行时生成，开局立即生成一个并每 5 秒补充，最多同时存活 5 个：网络根预制体留在 Resources，视觉模型、材质与 Avatar 通过 `enemy_01` 目录从 `enemys` AssetBundle 装配，客户端按同步的敌人 ID 重建外观。服务端运行纯 C# 行为树与 NavMesh 寻路，客户端只接收位移、生命与动画状态；攻击策略、生命结算与表现分层实现。行为树的节点模型、黑板与当前树结构见 [ai-behavior-tree.md](ai-behavior-tree.md)，本文覆盖敌人系统的整体组成、关键决策、运行流程、网络同步与扩展方式。

## 1. 设计目标与范围

- **服务端权威**：感知、决策、寻路与伤害结算只在服务端执行；纯客户端禁用 `NavMeshAgent`，仅通过 `NetworkTransformHybrid` 与 `NetworkAnimator` 接收表现，生命值由 `SyncVar` 同步。
- **逻辑与表现分离**：行为树是纯 C#，节点不继承 `MonoBehaviour`；转身、行走、攻击与死亡动画留在渲染帧和 Animator。
- **基类与派生分离**：`EnemyAIBase` 承担通用 AI 骨架，`MeleeEnemyAI` 只提供近战攻击策略；攻击方式通过 `IAttackBehaviour` 策略接口隔离。
- **独立生命组件**：`EnemyHealth` 与 `PlayerHealth` 分离，由服务端射击管线结算，死亡事件与生命值分别同步。
- **固定节拍决策**：默认每 0.1 秒决策一次；启动时随机相位错峰，卡顿后丢弃多余积累。`LogicUpdate` 是统一的固定节拍入口，`OnLogicUpdate` 供派生类追加逻辑。
- **当前范围**：单个近战敌人、单出生点开局立即生成并每 5 秒补充至存活上限 5；按波次配置刷新、远程/范围敌人、血条、受击硬直、掉落等尚未实现。

| 已实现 | 尚未实现 |
| --- | --- |
| 巡逻、索敌、追击、近战攻击、死亡与尸体清理 | 远程/范围攻击、视线遮挡、前摇/预警 |
| 服务端权威 AI 与射击伤害结算 | 波次配置、掉落、重生 |
| 运行时装配、出生点周期生成与客户端重建 | 敌人血条、受击硬直、群体仇恨协同 |
| 位移、生命、动画网络同步 | 专用服务器跳过视觉装配 |

## 2. 关键设计决策

| 决策 | 选择 | 理由 | 备选方案 |
| --- | --- | --- | --- |
| 决策执行位置 | 仅服务端 | 避免客户端作弊与多端不一致；Dedicated Server 无图形也能运行 | 客户端预测 / 客户端独立 AI |
| 生成方式 | 服务端启动时按出生点生成，每 5 秒补充至存活上限 5 | 开局即可进入战斗，击杀后自动补充，上限避免无限堆积；场景不再摆放敌人实例 | 在场景中摆放敌人实例、运行时对象池、按波次配置刷新 |
| 动画控制器 | 留在网络根预制体 | 客户端生成时控制器已就绪，避免 `NetworkAnimator` 参数与层数失配 | 控制器随 AB 加载、壳控制器覆盖剪辑 |
| 决策方式 | 纯 C# 行为树 + 黑板 | 条件打断与优先级管理清晰，零第三方依赖，节点可脱离 `MonoBehaviour` 运行 | 状态机、NodeCanvas 等插件 |
| 攻击方式 | `IAttackBehaviour` 策略接口 | 远程/范围敌人只需新增策略实现，不改行为树与节点 | 近战逻辑硬编码在攻击节点 |
| 生命组件 | 独立 `EnemyHealth` | 敌人与玩家的死亡表现、生命周期、后续掉落与 UI 均不同 | 复用 `PlayerHealth` |
| 尸体处理 | 死亡 3 秒后服务端 `NetworkServer.Destroy` | 移除尸体并释放网络对象，网络销毁自动同步到客户端 | 尸体常驻场景、对象池回收复用 |
| 决策节拍 | 固定步长 + 随机相位 + 卡顿丢弃 | 与渲染帧率解耦、多敌人错峰、防止卡顿后连续追帧 | Unity `FixedUpdate`、每帧决策 |
| 扩展边界 | 密封生命周期 + 受控钩子 | 派生类无法误跳过初始化或感知/行为树核心流程 | 生命周期全部 `virtual` |

## 3. 系统组成

### 3.1 组件关系

```mermaid
flowchart LR
    subgraph Server["服务端（Server / Host）"]
        AI["EnemyAIBase / MeleeEnemyAI"]
        BT["行为树 + 黑板"]
        Agent["NavMeshAgent"]
        EH["EnemyHealth"]
        Anim["Animator / NetworkAnimator"]
        Attack["IAttackBehaviour / MeleeAttackBehaviour"]
        Shot["ServerWeapon / ShotCollision"]
        PlayerHP["PlayerHealth"]

        AI --> BT
        AI --> Agent
        AI --> Anim
        AI -->|订阅 Death| EH
        BT --> Attack
        Attack --> PlayerHP
        Shot -->|ServerTakeDamage| EH
    end

    subgraph Client["客户端"]
        NTH["NetworkTransformHybrid"]
        NA["NetworkAnimator"]
        EHClient["EnemyHealth（SyncVar）"]
    end

    Agent -. 位置/旋转 .-> NTH
    Anim -. 动画参数 .-> NA
    EH -. health .-> EHClient
```

### 3.2 组件职责

| 组件 | 位置 | 职责 |
| --- | --- | --- |
| `EnemyAIBase` | [EnemyAIBase.cs](../Client/Assets/Scripts/Net/AI/EnemyAIBase.cs) | 抽象基类：组件装配、Mirror 生命周期、固定节拍、感知、转身降速、默认行为树、动画与死亡处理 |
| `MeleeEnemyAI` | [MeleeEnemyAI.cs](../Client/Assets/Scripts/Net/AI/MeleeEnemyAI.cs) | 近战派生类：持有 `meleeAttack` 策略并在 `AttackBehaviour` 中返回 |
| 行为树框架 | [BehaviorTree/](../Client/Assets/Scripts/GamePlay/AI/BehaviorTree/) | `BTNode`、`Selector`、`Sequence`、`Blackboard`、`NodeState` |
| 条件与动作节点 | [Conditions/](../Client/Assets/Scripts/GamePlay/AI/Conditions/) · [Actions/](../Client/Assets/Scripts/GamePlay/AI/Actions/) | 目标存在、射程判断、追击、巡逻、执行攻击 |
| `IAttackBehaviour` / `MeleeAttackBehaviour` | [Combat/](../Client/Assets/Scripts/GamePlay/AI/Combat/) | 攻击策略接口与近战实现：射程、冷却、伤害结算 |
| `EnemyHealth` | [EnemyHealth.cs](../Client/Assets/Scripts/Net/AI/EnemyHealth.cs) | 敌人最大/当前生命、受击结算、死亡事件与服务端广播 |
| `EnemyCatalog` / `EnemyFactory` | [Shared/Enemies/](../Client/Assets/Scripts/Shared/Enemies/) | 敌人目录与 AB 装配会话：按 ID 获取视觉预制体与 Avatar，服务端与客户端共用 |
| `ClientEnemySpawner` | [ClientEnemySpawner.cs](../Client/Assets/Scripts/Client/AI/ClientEnemySpawner.cs) | 同步 `enemyId`，客户端据此生成本地外观 |
| `ServerEnemySpawner` / `EnemySpawnPoint` | [Server/AI/](../Client/Assets/Scripts/Server/AI/) | 出生点标记与周期生成：开局立即生成、每 5 秒补充、存活上限控制 |
| `Animator` / `NetworkAnimator` | 场景 + [enemy_01.controller](../Client/Assets/GameAssets/Animations/EnemyAnims/enemy_01/enemy_01.controller) | `Walking`、`Attack`、`Death` 参数与待机/行走/攻击/死亡状态 |
| `NavMeshAgent` / `NavMeshSurface` | 场景 `enemy_01`、`NavMeshMgr` | 服务端寻路移动；导航网格由 `NavMeshMgr` 烘焙 |
| `NetworkIdentity` / `NetworkTransformHybrid` | 场景 `enemy_01` | 场景网络对象身份与位移/旋转同步 |
| `ServerWeapon` / `ShotCollision` | [Server/Combat/](../Client/Assets/Scripts/Server/Combat/) | 玩家射击的服务端射线结算，命中敌人时调用 `EnemyHealth.ServerTakeDamage` |

### 3.3 场景节点与关键参数

```text
EnemySpawnPoint_enemy_01（场景标记，只含 enemyId 与位姿）
enemy_01（服务端运行时生成的网络根，来自 Resources）
├─ 网络：NetworkIdentity、NetworkTransformHybrid、ClientEnemySpawner
├─ AI：MeleeEnemyAI（继承 EnemyAIBase）、NavMeshAgent
├─ 生命：EnemyHealth、CapsuleCollider（受击碰撞体）
├─ 表现：Animator（控制器在根上，Avatar 由目录装配）、NetworkAnimator
└─ 子物体：enemy_01_prefab（从 enemys 包实例化的视觉模型，无碰撞体与 Animator）
```

- `CapsuleCollider` 非 Trigger，半径 0.2、高 1、中心 `(0, 0.5, 0)`，供服务端射击射线命中。
- `enemy_01_prefab` 由 `EnemyFactory` 在运行时从 `enemys` 包实例化，根位移已归零；动画由根节点 `Animator` 驱动，其控制器引用 `enemy_01.controller`，Avatar 留空由目录装配。
- 根预制体位于 `Client/Assets/Resources/Prefabs/enemy_01.prefab`，并注册在场景 `NetworkManager.spawnPrefabs` 中，客户端按 `assetId` 生成同一预制体。
- `NavMeshMgr` 挂载 `NavMeshSurface`，导航数据见 [NavMesh-NavMeshMgr.asset](../Client/Assets/Scenes/TestScene/NavMesh-NavMeshMgr.asset)；改动场景后需要重新烘焙。

| 参数 | 根预制体值 | 代码默认 | 说明 |
| --- | --- | --- | --- |
| `detectionRadius` | 5 | 10 | 进入该半径后索敌 |
| `chaseRadius` | 10 | 18 | 超出后脱战，与检测半径形成滞后区间 |
| `patrolRadius` | 12 | 12 | 出生点附近的巡逻采样半径 |
| `patrolWaitTime` | 2.5 | 2.5 | 到达巡逻点后的停留时间（秒） |
| `tickInterval` | 0.1 | 0.1 | 固定决策步长（秒） |
| `meleeAttack.attackRange` | 1.5 | 2 | 近战射程 |
| `meleeAttack.attackCooldown` | 1 | 1.5 | 攻击冷却（秒） |
| `meleeAttack.damage` | 20 | 20 | 单次伤害 |
| `moveTurnSpeed` | 360 | 360 | 移动时的转身速度（度/秒） |
| `attackTurnSpeed` | 720 | 720 | 攻击时的转身速度（度/秒） |
| `brakeAngle` | 90 | 90 | 转身降速的夹角阈值（度） |
| `minMoveSpeedFactor` | 0.2 | 0.2 | 最大夹角时保留的最低速度比例 |
| `maxHealth` | 100 | 100 | 敌人最大生命值 |
| `corpseLifetime` | 3 | 3 | 死亡后尸体保留时间（秒） |

根预制体与出生点配置覆盖代码默认值，以 `Client/Assets/Resources/Prefabs/enemy_01.prefab` 当前配置为准。`NavMeshAgent` 在根预制体中配置为速度 2、加速度 8、半径 0.5、高度 2；内置旋转由代码关闭，转身统一由 `EnemyAIBase` 计算。

生成节奏由 `ServerEnemySpawner` 的常量控制：生成间隔 5 秒、同时存活上限 5 个；当前只使用场景中的第一个 `EnemySpawnPoint`，多余出生点会被忽略。

### 3.4 文件组织

| 范围 | 文件 |
| --- | --- |
| 敌人控制器 | [EnemyAIBase.cs](../Client/Assets/Scripts/Net/AI/EnemyAIBase.cs) · [MeleeEnemyAI.cs](../Client/Assets/Scripts/Net/AI/MeleeEnemyAI.cs) · [EnemyHealth.cs](../Client/Assets/Scripts/Net/AI/EnemyHealth.cs) |
| 行为树框架 | [BehaviorTree/](../Client/Assets/Scripts/GamePlay/AI/BehaviorTree/) · [Conditions/](../Client/Assets/Scripts/GamePlay/AI/Conditions/) · [Actions/](../Client/Assets/Scripts/GamePlay/AI/Actions/) |
| 攻击策略 | [IAttackBehaviour.cs](../Client/Assets/Scripts/GamePlay/AI/Combat/IAttackBehaviour.cs) · [MeleeAttackBehaviour.cs](../Client/Assets/Scripts/GamePlay/AI/Combat/MeleeAttackBehaviour.cs) |
| 伤害管线 | [ServerWeapon.cs](../Client/Assets/Scripts/Server/Combat/ServerWeapon.cs) · [ShotCollision.cs](../Client/Assets/Scripts/Server/Combat/ShotCollision.cs) |
| 敌人目录与装配 | [EnemyCatalog.asset](../Client/Assets/GameAssets/Enemys/EnemyCatalog.asset) · [EnemyCatalog.cs](../Client/Assets/Scripts/Shared/Enemies/EnemyCatalog.cs) · [EnemyFactory.cs](../Client/Assets/Scripts/Shared/Enemies/EnemyFactory.cs) |
| 生成入口 | [ClientEnemySpawner.cs](../Client/Assets/Scripts/Client/AI/ClientEnemySpawner.cs) · [EnemySpawnPoint.cs](../Client/Assets/Scripts/Server/AI/EnemySpawnPoint.cs) · [ServerEnemySpawner.cs](../Client/Assets/Scripts/Server/AI/ServerEnemySpawner.cs) |
| 资源包 | `enemys`（目录、视觉、模型、材质）；`weapons`（视觉内嵌套武器的依赖） |
| 资源与场景 | [enemy_01_prefab.prefab](../Client/Assets/GameAssets/Enemys/enemy_01/enemy_01_prefab.prefab) · [enemy_01.controller](../Client/Assets/GameAssets/Animations/EnemyAnims/enemy_01/enemy_01.controller) · [TestScene.unity](../Client/Assets/Scenes/TestScene.unity) |
| 行为树细节 | [ai-behavior-tree.md](ai-behavior-tree.md) |

## 4. 运行流程

### 4.1 生命周期

```mermaid
flowchart TD
    Spawner["CharacterNetworkManager.OnStartServer：确定出生点并立即生成"]
    Spawner --> Assemble["EnemyFactory：赋 Avatar、挂视觉、Rebind"]
    Refill["CharacterNetworkManager.Update：每满 5 秒且存活不足 5"] --> Assemble
    Assemble --> Spawn["写入 enemyId 并 NetworkServer.Spawn"]
    Spawn --> Awake["Awake：缓存组件与基准速度"]
    Awake --> Server["OnStartServer：启用代理、初始化黑板、构建树、订阅死亡"]
    Server --> Loop["Update（仅服务端且存活）"]
    Loop --> Face["每帧：转身与转身降速"]
    Face --> Timer{"累计时间 ≥ tickInterval？"}
    Timer -->|否| Walk["每帧：更新 Walking"]
    Timer -->|是| Logic["LogicUpdate：感知 → 行为树 → OnLogicUpdate"]
    Logic --> Walk
    Server --> Client["OnStartClient：纯客户端禁用 NavMeshAgent"]
    ClientSpawn["ClientEnemySpawner（客户端）：按同步 ID 生成外观"]
    DeathEvent["EnemyHealth.Death"] --> Death["OnServerDeath：停止代理、重置树、Death=true、3 秒后销毁"]
```

- 生成：`CharacterNetworkManager.OnStartServer` 调用 `ServerEnemySpawner.StartSpawning`，取场景中的第一个 `EnemySpawnPoint` 在标记位姿实例化根预制体并立即生成第一个敌人；`EnemyFactory` 装配外观后写入 `enemyId` 并 `NetworkServer.Spawn`。
- 周期补充：`CharacterNetworkManager.Update` 每帧调用 `ServerEnemySpawner.Tick`，累计满 5 秒且场景内存活敌人（未阵亡的 `EnemyHealth`）少于 5 个时，在同一出生点再生成一个；达到上限的周期跳过生成，敌人阵亡后下一个周期继续补充。
- `Awake`（基类私有）：缓存 `NavMeshAgent`、`EnemyHealth`、`Animator`、`NetworkAnimator`，记录代理基准速度。
- `OnStartServer`（密封）：启用代理、关闭内置旋转（`updateRotation = false`）、初始化黑板与随机相位、构建行为树、订阅 `EnemyHealth.Death`。
- `OnStartClient`（密封）：纯客户端禁用 `NavMeshAgent`；Host 的服务端标志为真，代理保持启用。
- 客户端生成：`ClientEnemySpawner` 在 `OnStartClient` 或同步钩子中按 `enemyId` 调用同一 `EnemyFactory` 装配外观；失败只记录错误，不断开连接。
- `Update`（基类私有）：仅在服务端且存活时驱动。每帧处理转身与转身降速；累加器到 `tickInterval` 时调用 `LogicUpdate`；每帧更新 `Walking`。
- `LogicUpdate`（私有）：`UpdatePerception` 刷新目标 → `behaviorTreeRoot.Tick` 决策 → `OnLogicUpdate` 派生钩子。
- 死亡：`EnemyHealth.Death` 触发 `OnServerDeath`，停止代理、重置行为树并播放死亡动画；3 秒后服务端通过 `NetworkServer.Destroy` 移除尸体，客户端随网络销毁同步消失。

### 4.2 感知与决策

- 每次决策前由 `UpdatePerception` 维护黑板中的 `Target`：当前目标超出 `chaseRadius` 或已死亡时清空；没有目标时在 `detectionRadius` 内用 `OverlapSphereNonAlloc` 找到最近的存活玩家。
- 场景配置检测半径 5、脱战半径 10，形成滞后区间，避免玩家在临界距离反复进出导致状态抖动。
- 根选择器按「攻击 → 追击 → 巡逻」的优先级尝试分支；节点组成、黑板键与分支细节见 [ai-behavior-tree.md](ai-behavior-tree.md)。

### 4.3 攻击与伤害

#### 敌人攻击玩家

```mermaid
sequenceDiagram
    participant AI as EnemyAIBase
    participant BT as PerformAttackAction
    participant MB as MeleeAttackBehaviour
    participant PH as PlayerHealth
    participant NA as NetworkAnimator

    AI->>BT: 固定节拍 Tick
    BT->>MB: CanAttack / ExecuteAttack
    MB->>PH: ServerTakeDemage(damage, attackerNetId)
    BT->>AI: 黑板回调 TriggerAttackAnim
    AI->>NA: SetTrigger("Attack")
```

- 攻击分支要求目标存在且在射程内；`PerformAttackAction` 停止代理、锁定朝向，并按冷却执行攻击。
- `MeleeAttackBehaviour` 在射程与冷却都满足时结算伤害；场景配置为射程 1.5、冷却 1 秒、伤害 20。
- 伤害在冷却就绪时即时结算，不依赖动画帧事件；攻击动画通过黑板回调交给 `NetworkAnimator` 同步。

#### 玩家射击敌人

```mermaid
sequenceDiagram
    participant SW as ServerWeapon
    participant SC as ShotCollision
    participant EH as EnemyHealth

    SW->>SC: 射线 / 枪口重叠查询
    SC-->>SW: EnemyHealth（跳过已死亡敌人）
    SW->>EH: ServerTakeDamage(damage, shooterNetId)
    EH->>EH: SyncVar health 扣减
    EH->>EH: health 归零 → Death 事件 + RpcOnDeath
```

- `ServerWeapon` 在服务端按点击偏航重建枪口并做射线查询；`ShotCollision` 用玩家受击层识别玩家，其余碰撞体通过 `GetComponentInParent<EnemyHealth>()` 识别敌人。
- 子弹（`Bullet`）只播放飞行表现，伤害由服务端射线结算；已死亡敌人会被 `ShotCollision` 跳过，不再受击。
- `EnemyHealth` 用 `SyncVar` 保存当前生命，扣减后由同步钩子通知客户端；生命归零时触发服务端 `Death` 事件并广播 `RpcOnDeath`。

### 4.4 死亡

- 服务端：`EnemyHealth` 生命归零 → 触发 `Death` → `EnemyAIBase.OnServerDeath` 标记死亡、停止并禁用代理、重置行为树、关闭 `Walking` 并打开 `Death`，同时启动 3 秒的尸体销毁倒计时。
- 客户端：`Death` 参数由 `NetworkAnimator` 同步，播放死亡动画；`RpcOnDeath` 会在客户端触发 `EnemyHealth.Death` 事件（当前无订阅者）。
- 死亡 3 秒后，服务端调用 `NetworkServer.Destroy` 销毁网络对象，客户端随网络销毁移除尸体；敌人不重生，后续伤害因 `EnemyHealth` 的存活校验被忽略，也不会再被选为目标。

### 4.5 网络同步

| 数据 / 表现 | 同步机制 | 说明 |
| --- | --- | --- |
| 位置 / 旋转 | `NetworkTransformHybrid` | 服务端权威，客户端插值，仅变化时发送 |
| `Walking`（Bool） | `NetworkAnimator` | 服务端每帧根据代理速度设置 |
| `Attack`（Trigger） | `NetworkAnimator` | 攻击执行时触发 |
| `Death`（Bool） | `NetworkAnimator` | 死亡时置为 true |
| `health`（int） | `SyncVar` + 同步钩子 | 服务端扣血，客户端触发 `HealthChanged` |
| AI 决策 / 寻路 / 伤害 | 仅服务端 | 客户端禁用代理，不运行 AI |
| 敌人对象 | 服务端 `NetworkServer.Spawn` | `assetId` 对应注册的 `enemy_01.prefab`，`enemyId` 随生成消息同步 |
| 尸体移除 | 服务端 `NetworkServer.Destroy` | 死亡 3 秒后销毁网络对象，客户端同步移除 |

`NetworkAnimator` 的 `clientAuthority` 为 false，动画参数只由服务端驱动；Host 的客户端侧复用服务端实例，不重复运行 AI。

## 5. 扩展方式

| 目标 | 做法 |
| --- | --- |
| 新增攻击方式（远程/范围） | 实现 `IAttackBehaviour`，由派生敌人在 `AttackBehaviour` 属性中返回；射程条件与攻击节点只依赖接口 |
| 新增敌人类型 | 继承 `EnemyAIBase`，实现 `AttackBehaviour`；默认行为树直接复用，需要不同分支时覆写 `BuildBehaviorTree`、`BuildAttackBranch`、`BuildChaseBranch` 或 `BuildPatrolBranch`。同时新增网络根预制体（注册 `spawnPrefabs`）、视觉资源与目录条目，再在出生点选择对应 `enemyId` |
| 追加固定节拍逻辑 | 在派生类覆写 `OnLogicUpdate(step)`；它在感知与行为树之后调用，用于追加逻辑，不能替换核心流程 |
| 新增行为节点 | 继承 `BTNode`；条件只返回 `Success` / `Failure`，动作返回 `Running` 并在 `OnEnter` / `OnExit` 管理状态；通过黑板键共享数据 |
| 多出生点 / 波次 | 当前只使用第一个出生点循环补充；多出生点可扩展 `StartSpawning` 的选点逻辑，按波次配置刷新可替换 `Tick` 的计时与上限判断，复用同一根预制体与目录 |
| 血条 / 受击 / 掉落 | 订阅 `EnemyHealth.HealthChanged` 或 `Death` 事件；当前没有敌人 UI、受击硬直或掉落实现 |

固定节拍入口已抽成 `LogicUpdate` 与 `OnLogicUpdate`。调度器类（`FixedStepTicker`）与逻辑主体类（`EnemyBrain`）的进一步拆分，等出现第二个固定节拍消费者或第二个 AI 类型时再做。

## 6. 已知限制与后续规划

- 敌人由服务端在固定出生点开局生成并每 5 秒补充至存活上限 5；没有按波次配置刷新、精英配置或重生，生成节奏与上限写死在 `ServerEnemySpawner`。
- 专用服务器同样会加载 `enemys` 包并装配视觉模型，尚未按专用服务器裁剪。
- 晚加入客户端在装配后需要保持已同步的死亡姿态；`Rebind` 对状态机的影响需实测，若被重置则在装配结束后补一次死亡参数。
- 未实现远程/范围敌人、视线遮挡、保持距离、前摇/预警；近战伤害在冷却就绪时即时结算。
- 没有敌人血条、受击硬直、掉落或重生；尸体在死亡 3 秒后销毁，没有对象池复用。
- 没有群体仇恨、协同包抄或集火逻辑。
- 导航网格依赖场景烘焙，改动场景后需要重新烘焙 `NavMeshMgr`。
- 客户端已具备 `EnemyHealth.HealthChanged` 与 `Death` 事件，但当前没有订阅者。
- 验证方式：Unity 编译通过后以 Host 启动，检查开局生成、5 秒补充与存活上限、外观装配、巡逻、索敌追击、近战攻击、死亡与联机同步；功能测试按项目约定需明确要求后再做。

## 7. 相关文档

- [ai-behavior-tree.md](ai-behavior-tree.md)：节点模型、黑板、当前行为树与扩展细节。
- [character-runtime-assembly.md](character-runtime-assembly.md)：玩家角色的生成、装配与网络同步，可作为敌人网络对象的对比参考。
- [architecture-overview.md](architecture-overview.md)：项目整体模块划分与依赖。
