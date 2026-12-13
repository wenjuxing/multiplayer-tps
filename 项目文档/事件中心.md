# 事件中心

`EventCenter` 提供同一进程内的强类型事件订阅与发布，用来连接没有直接引用关系的模块。它只解决“某个事实已经发生，需要通知多处”的问题，不替代对象自身事件、Mirror 的 RPC/SyncVar，也不做跨机器传输。

- 总线实现：[EventCenter.cs](../Client/Assets/Scripts/Shared/Events/EventCenter.cs)
- 事件载荷：[GameEvents.cs](../Client/Assets/Scripts/Shared/Events/GameEvents.cs)

## 使用方式

```csharp
// 在启用时订阅，在失活时退订
private void OnEnable() {
    EventCenter.Subscribe<LoginSucceededEvent>(OnLoginSucceeded);
}

private void OnDisable() {
    EventCenter.Unsubscribe<LoginSucceededEvent>(OnLoginSucceeded);
}

// 在状态提交完成后发布已发生的事实
EventCenter.Publish(new EnemyDiedEvent(netId, enemyId));
```

载荷使用 `readonly struct`，发布路径不分配快照；同一处理器重复订阅只保留一份，避免界面或计数被重复刷新。

## 事件归属与发布规则

| 规则 | 说明 |
| --- | --- |
| 只描述事实 | 事件名使用过去式，载荷只读。点击、按键、请求等意图继续走直接调用，不通过总线转成命令。 |
| 由状态拥有者发布 | 登录结果由 `AccountAuthenticator` 发布，玩家会话由本地玩家组件发布，敌人死亡由 `EnemyHealth` 发布。消费方不自行猜测和补发。 |
| 每个进程只发布一次 | 服务端权威事实由服务端视图发布，独立客户端由客户端视图发布。Host 上服务端和客户端同进程，客户端视图必须用 `if (!isServer)` 等守卫避免重复发布。 |
| 不保存最近状态 | 总线不缓存、不回放。订阅方在 `OnEnable` 主动读取当前状态（如 `NetworkClient.localPlayer`、`Health`），之后靠事件更新。 |
| 同步投递 | 发布时按订阅顺序同步调用，不保证跨事件的先后。依赖顺序的流程由发布方在一个方法内显式排列。 |

## 订阅生命周期

- 在 `OnEnable` 订阅，在 `OnDisable` 退订，和现有 UI 生命周期一致。
- 订阅者对象被销毁但未退订时，总线会跳过并清理失效委托，同时输出警告；其他订阅者不受影响。
- 单个订阅者抛出异常时，总线记录事件类型和异常后继续投递，不中断其余订阅者。
- 进入播放模式时清空所有静态通道，避免关闭域重载后残留上个会话的订阅者。

## 首批事件

| 事件 | 发布方 | 主要消费方 |
| --- | --- | --- |
| `LoginSucceededEvent` | `AccountAuthenticator`（客户端响应） | `LoginPanel`、后续大厅或 HUD |
| `LoginFailedEvent` | `AccountAuthenticator`（客户端响应） | `LoginPanel` |
| `RegisterSucceededEvent` | `AccountAuthenticator`（客户端响应） | `LoginPanel` |
| `RegisterFailedEvent` | `AccountAuthenticator`（客户端响应） | `LoginPanel` |
| `LocalPlayerSpawnedEvent` | `LocalPlayerSessionReporter`（`isLocalPlayer`） | HUD、对局界面 |
| `LocalPlayerDespawnedEvent` | `LocalPlayerSessionReporter`（角色移除、断线、主动退出） | HUD、对局界面 |
| `EnemyDiedEvent` | `EnemyHealth`（服务端 `ServerTakeDamage`；客户端 `RpcOnDeath` 且 `!isServer`） | `ServerEnemySpawner`、击杀提示、后续计分 |

## 不做什么

- 不做跨进程投递：服务端发布的事件不会自动到达远程客户端，跨机器状态仍由 `SyncVar`、`ClientRpc` 等网络同步负责。
- 不替代对象自身事件：`PlayerHealth.HealthChanged`、`EnemyHealth.Death` 继续服务单个对象内部的订阅方。
- 不做粘性事件、事件回放、持久化或事件溯源。
- 不把输入、请求和玩法指令放进总线。

## 新增事件步骤

1. 在 `GameEvents.cs` 添加只读载荷，字段只包含描述事实所需的数据。
2. 在拥有该状态的模块里，于状态提交完成之后发布；Host 双身份下确认只有一个视图发布。
3. 消费方在 `OnEnable` 订阅、`OnDisable` 退订，并在订阅时读取一次当前状态，处理订阅前已经发生的变化。
4. 在本文件的“首批事件”表补充发布方和消费方，并确认没有把命令或跨机器同步放进事件。
