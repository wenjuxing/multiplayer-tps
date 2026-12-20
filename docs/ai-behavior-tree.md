# AI 行为树

本文介绍项目中敌人 AI 行为树的结构与运行原理，代码位于 [Client/Assets/Scripts/GamePlay/AI](../Client/Assets/Scripts/GamePlay/AI/)；通用行为由抽象基类 [EnemyAIBase.cs](../Client/Assets/Scripts/Net/AI/EnemyAIBase.cs) 驱动，当前近战敌人 [MeleeEnemyAI.cs](../Client/Assets/Scripts/Net/AI/MeleeEnemyAI.cs) 提供攻击策略。敌人系统的整体组成、生命周期、网络同步与扩展方式见 [enemy-system-design.md](enemy-system-design.md)。

## 1. 设计思路

- **纯 C# 实现**：节点是普通类，不继承 `MonoBehaviour`，不需要可视化编辑器资产，树结构由代码直接组装。
- **服务端权威**：只有服务端执行感知、决策与寻路；纯客户端禁用 `NavMeshAgent`，仅接收同步后的位置与动画。
- **数据与逻辑分离**：节点之间不直接引用彼此，也不持有场景对象，统一通过黑板读写共享数据。
- **基类与派生分离**：感知、寻路、转身、决策节拍与死亡等通用行为集中在 `EnemyAIBase`；攻击策略与必要的分支差异由派生敌人类型提供，当前敌人为 `MeleeEnemyAI`。
- **决策与表现解耦**：行为树按固定步长 `tickInterval`（默认 0.1 秒）决策；转身、转身降速、行走动画等连续表现留在渲染帧更新。
- **优先级分支**：根选择器按「攻击 → 追击 → 巡逻」的顺序尝试，靠前的分支可用时不会执行靠后的分支。
- **每个敌人一棵树**：`EnemyAIBase` 在 `OnStartServer` 中调用 `BuildBehaviorTree`，为当前实例创建独立节点对象，节点内的运行状态不跨实例共享。

## 2. 文件组织

| 文件 | 职责 |
| --- | --- |
| [NodeState.cs](../Client/Assets/Scripts/GamePlay/AI/BehaviorTree/NodeState.cs) | 节点运行状态枚举 |
| [BTNode.cs](../Client/Assets/Scripts/GamePlay/AI/BehaviorTree/BTNode.cs) | 所有节点的抽象基类，统一生命周期 |
| [Blackboard.cs](../Client/Assets/Scripts/GamePlay/AI/BehaviorTree/Blackboard.cs) | 泛型键值共享数据 |
| [Sequence.cs](../Client/Assets/Scripts/GamePlay/AI/BehaviorTree/Composites/Sequence.cs) | 顺序组合节点 |
| [Selector.cs](../Client/Assets/Scripts/GamePlay/AI/BehaviorTree/Composites/Selector.cs) | 优先级选择组合节点 |
| [BTAction.cs](../Client/Assets/Scripts/GamePlay/AI/BehaviorTree/Nodes/BTAction.cs) | 委托式动作叶子节点 |
| [BTCondition.cs](../Client/Assets/Scripts/GamePlay/AI/BehaviorTree/Nodes/BTCondition.cs) | 委托式条件叶子节点 |
| [EnemyAIBase.cs](../Client/Assets/Scripts/Net/AI/EnemyAIBase.cs) | 敌人 AI 抽象基类：生命周期、感知、转身降速、决策节拍与默认行为树组装 |
| [MeleeEnemyAI.cs](../Client/Assets/Scripts/Net/AI/MeleeEnemyAI.cs) | 近战敌人派生类：向基类提供近战攻击策略 |
| [Conditions/](../Client/Assets/Scripts/GamePlay/AI/Conditions/) | 当前敌人使用的条件节点 |
| [Actions/](../Client/Assets/Scripts/GamePlay/AI/Actions/) | 当前敌人使用的动作节点 |
| [Combat/](../Client/Assets/Scripts/GamePlay/AI/Combat/) | 攻击策略接口与近战实现 |

## 3. 节点模型

### 3.1 状态与生命周期

节点运行后返回三种状态之一：

| 状态 | 含义 |
| --- | --- |
| `Running` | 仍在执行，父节点下次 Tick 会继续调用该节点 |
| `Success` | 执行成功 |
| `Failure` | 执行失败 |

`BTNode.Tick` 统一调度生命周期，所有节点都遵循同一套进入、更新、退出规则：

```mermaid
flowchart TD
    Tick["Tick(blackboard)"] --> Running{"当前 State 是 Running？"}
    Running -->|否| Enter["OnEnter"]
    Running -->|是| Update["OnUpdate 返回新状态"]
    Enter --> Update
    Update --> Done{"新状态仍是 Running？"}
    Done -->|是| Return1["返回 Running"]
    Done -->|否| Exit["OnExit"]
    Exit --> Return2["返回状态"]
```

- 节点从非运行状态进入时，先执行一次 `OnEnter`；持续运行期间不会重复进入。
- 节点在完成的那一帧执行 `OnExit`，随后状态保持为 `Success` 或 `Failure`，直到被重置。
- `Reset` 把节点状态恢复为 `Failure`，组合节点会递归重置所有子节点。

### 3.2 组合节点

组合节点负责控制子节点的执行顺序，本身不做业务判断。

| 节点 | 执行规则 | 无子节点时 |
| --- | --- | --- |
| `Sequence` | 从左到右依次执行；任一子节点失败则整体失败；任一子节点运行中则整体运行中；全部成功才成功 | `Success` |
| `Selector` | 每轮决策都从最高优先级（最左）重新评估；任一子节点成功则整体成功；任一子节点运行中则整体运行中；全部失败才失败 | `Failure` |

`Sequence` 用 `currentChildIndex` 记录当前进度，`Selector` 每轮都从最高优先级重新评估：

- `Sequence` 中子节点返回 `Running` 时，组合节点保持 `Running`，下一轮 Tick 从同一个子节点继续。
- `Selector` 每轮依次评估子节点，运行中的低优先级分支可被满足条件的高优先级分支抢占。
- 子节点返回 `Success`（`Sequence`）或 `Failure`（`Selector`）时，同一轮 Tick 内继续尝试下一个子节点。
- 组合节点整体退出时重置索引，并 `Reset` 所有子节点，为下一次进入做准备。

> **优先级抢占与分支内记忆**：`Selector` 每轮从最高优先级重新评估，低优先级分支运行中时，更高优先级分支一旦条件满足就会接管。分支内部的 `Sequence` 仍带记忆：攻击分支进入 `PerformAttackAction` 并持续返回 `Running` 时，`HasTargetCondition` 和 `InAttackRangeCondition` 不会重复评估；因此需要中途打断的分支，应由正在运行的动作节点主动检查失效条件并返回 `Failure`，例如 `PerformAttackAction` 在目标离开射程时返回 `Failure` 交还追击分支。

### 3.3 叶子节点

叶子节点是行为的实际执行者，分为两类：

- **条件节点**：只返回 `Success` 或 `Failure`，不返回 `Running`。例如 [HasTargetCondition.cs](../Client/Assets/Scripts/GamePlay/AI/Conditions/HasTargetCondition.cs) 检查黑板中的目标是否存在且存活，[InAttackRangeCondition.cs](../Client/Assets/Scripts/GamePlay/AI/Conditions/InAttackRangeCondition.cs) 检查目标是否在攻击策略的射程内。
- **动作节点**：执行具体行为。持续行为返回 `Running`，在 `OnEnter` / `OnExit` 中获取和释放状态。例如 `ChaseTargetAction` 持续追击，`RandomPatrolAction` 完成一轮巡逻后返回 `Success`。

项目还提供 `BTAction` 和 `BTCondition` 两个委托式封装，可以在不新建类的情况下组合简单行为；当前敌人树使用的是独立节点类。

## 4. 黑板

`Blackboard` 用字符串键存储任意类型数据，提供 `Set`、`Get`、`TryGet`、`Has`、`Remove`、`Clear`。键名目前直接写在读写处，没有集中定义常量，新增数据时需保证写入与读取的键名一致。

| 键 | 类型 | 写入方 | 读取方 | 用途 |
| --- | --- | --- | --- | --- |
| `SelfTransform` | `Transform` | `EnemyAIBase.OnStartServer` | 射程条件、攻击动作 | 敌人自身变换 |
| `Agent` | `NavMeshAgent` | `EnemyAIBase.OnStartServer` | 追击、巡逻、攻击动作 | 寻路代理 |
| `SpawnPoint` | `Vector3` | `EnemyAIBase.OnStartServer` | `RandomPatrolAction` | 巡逻采样中心 |
| `NetId` | `uint` | `EnemyAIBase.OnStartServer` | `PerformAttackAction` | 攻击者网络 ID |
| `Target` | `Transform` | `EnemyAIBase.UpdatePerception` | 目标条件、射程条件、追击与攻击动作、`EnemyAIBase.UpdateFacingAndSpeed` | 当前目标 |
| `ShouldFaceTarget` | `bool` | `PerformAttackAction` | `EnemyAIBase.UpdateFacingAndSpeed` | 攻击期间是否每帧平滑转向目标 |
| `TriggerAttackAnim` | `Action` | `EnemyAIBase.OnStartServer` | `PerformAttackAction` | 触发攻击动画的回调，由 `EnemyAIBase` 注入并做网络同步 |
| `DeltaTime` | `float` | `EnemyAIBase.OnStartServer` | 暂无节点读取 | 预留的决策步长 |

黑板把树与网络层解耦：动作节点不引用 `NetworkBehaviour`，攻击动画等跨层操作通过 `TriggerAttackAnim` 回调完成。

## 5. 当前敌人行为树

```mermaid
flowchart TD
    Root["Selector 根节点"]
    Attack["Sequence 攻击分支"]
    Chase["Sequence 追击分支"]
    Patrol["Sequence 巡逻分支"]
    HasTarget1["HasTargetCondition"]
    InRange["InAttackRangeCondition"]
    PerformAttack["PerformAttackAction"]
    HasTarget2["HasTargetCondition"]
    ChaseTarget["ChaseTargetAction"]
    PatrolAction["RandomPatrolAction"]

    Root --> Attack
    Root --> Chase
    Root --> Patrol
    Attack --> HasTarget1
    HasTarget1 --> InRange
    InRange --> PerformAttack
    Chase --> HasTarget2
    HasTarget2 --> ChaseTarget
    Patrol --> PatrolAction
```

树由 `EnemyAIBase.BuildBehaviorTree` 组装（三个分支分别由 `BuildAttackBranch`、`BuildChaseBranch`、`BuildPatrolBranch` 提供，派生类可按需覆写），含义如下：

| 分支 | 组成 | 行为 |
| --- | --- | --- |
| 攻击 | `HasTargetCondition` → `InAttackRangeCondition` → `PerformAttackAction` | 目标有效且进入射程后，停止移动、转向目标，按冷却执行攻击；目标离开射程或失效时主动退出并恢复移动与朝向，交还追击分支 |
| 追击 | `HasTargetCondition` → `ChaseTargetAction` | 目标有效时驱动 `NavMeshAgent` 逼近，每 0.2 秒刷新一次寻路终点 |
| 巡逻 | `RandomPatrolAction` | 在出生点附近随机采样 NavMesh 可达点，到达后停留一段时间，再开始下一轮 |

### 攻击策略

攻击的具体参数与伤害结算不在行为树中，而由 `IAttackBehaviour` 策略接口承担：

| 成员 | 作用 |
| --- | --- |
| `AttackRange` | 攻击有效距离，供射程条件使用 |
| `AttackCooldown` | 攻击冷却时间 |
| `CanAttack` | 判断冷却与距离是否满足出手条件 |
| `ExecuteAttack` | 结算一次攻击伤害 |

当前实现为 [MeleeAttackBehaviour.cs](../Client/Assets/Scripts/GamePlay/AI/Combat/MeleeAttackBehaviour.cs)：在射程内且冷却就绪时，对目标的 `PlayerHealth` 造成伤害并刷新冷却。射程、冷却、伤害为序列化字段，可在 Inspector 中配置。`InAttackRangeCondition` 和 `PerformAttackAction` 只依赖接口；派生敌人类型在 `AttackBehaviour` 属性中返回不同实现即可切换攻击方式，无需改动树或节点。当前 `MeleeEnemyAI` 返回的就是上面的近战策略实例。

## 6. 运行流程

```mermaid
flowchart TD
    Start["EnemyAIBase.OnStartServer"] --> Board["初始化黑板固定数据"]
    Board --> Build["BuildBehaviorTree 组装节点"]
    Build --> Loop["Update（仅服务端且存活）"]
    Loop --> Face["每帧：转身与转身降速"]
    Face --> Timer{"累计时间达到 tickInterval？"}
    Timer -->|否| Walk["每帧：更新行走动画"]
    Timer -->|是| Logic["LogicUpdate：固定节拍入口"]
    Logic --> Perceive["UpdatePerception 刷新 Target"]
    Perceive --> Tick["root.Tick 驱动决策"]
    Tick --> Hook["OnLogicUpdate：派生类追加逻辑（默认空）"]
    Hook --> Walk
    Death["EnemyHealth.Death"] --> Stop["停止并禁用寻路代理、Reset 行为树、播放死亡动画"]
```

- **决策节拍**：`Update` 用累加器按 `tickInterval` 固定频率调用 `LogicUpdate`；启动时给计时器加一个随机偏移，避免多个敌人同帧触发物理扫描。卡顿后多余的时间会被丢弃，不会连续补跑多次决策。
- **逻辑更新入口**：`LogicUpdate(step)` 是密封的固定节拍入口，依次执行 `UpdatePerception` 刷新目标、`behaviorTreeRoot.Tick` 驱动决策、`OnLogicUpdate(step)` 钩子；钩子默认空实现，派生类可在不绕过感知与行为树的前提下追加固定节拍逻辑。
- **目标刷新**：每次决策前由 `UpdatePerception` 维护 `Target`。已有目标超出追击距离或死亡时清空；没有目标时在检测半径内用 `OverlapSphereNonAlloc` 找到最近的存活玩家。
- **连续表现**：转身由 `UpdateFacingAndSpeed` 在每帧插值——攻击时以 `attackTurnSpeed` 朝向目标，追击与巡逻时以 `moveTurnSpeed` 朝向代理的移动方向（代理内置旋转已关闭）。朝向与移动方向夹角越大，`agent.speed` 按 `brakeAngle`、`minMoveSpeedFactor` 降得越低，避免未转身先全速移动。行走动画由代理速度驱动并每帧同步，不受决策频率限制；攻击动画通过黑板回调交给 `NetworkAnimator` 同步。
- **死亡**：`EnemyHealth` 触发 `Death` 事件后，`EnemyAIBase` 标记死亡、停止并禁用导航代理、重置行为树，之后 `Update` 不再驱动 AI。

## 7. 扩展方式

| 目标 | 做法 |
| --- | --- |
| 新增条件 | 继承 `BTNode`，在 `OnUpdate` 中只返回 `Success` / `Failure`，数据从黑板读取 |
| 新增动作 | 继承 `BTNode`；持续行为返回 `Running`，在 `OnEnter` / `OnExit` 中获取和释放状态 |
| 新增分支 | 覆写 `BuildBehaviorTree` 或 `BuildAttackBranch` 等分支方法，用 `Sequence` / `Selector` 组装；根选择器中位置越靠前，优先级越高 |
| 新增攻击方式 | 实现 `IAttackBehaviour`，由派生敌人类型在 `AttackBehaviour` 属性中返回；默认攻击分支会把它传给 `InAttackRangeCondition` 和 `PerformAttackAction` |
| 新增敌人类型 | 继承 `EnemyAIBase`，实现 `AttackBehaviour` 属性；通用行为默认复用，需要视线、距离控制等差异时覆写 `BuildAttackBranch` 等方法 |
| 新增固定节拍逻辑 | 在派生类中覆写 `OnLogicUpdate(float step)`；它在每次决策的感知与行为树之后调用，用于追加逻辑，不能替换核心流程 |
| 新增共享数据 | 在 `OnStartServer` 写入黑板，节点按字符串键读取，保持键名一致 |

编写节点时注意：`Selector` 每轮重新评估抢占，但分支内部（`Sequence`）只在进入时评估前置条件，动作节点返回 `Running` 期间不会回头检查前面的条件；若某个分支需要被外部状态中断，应由动作节点在检测到失效条件时主动返回 `Failure`。
