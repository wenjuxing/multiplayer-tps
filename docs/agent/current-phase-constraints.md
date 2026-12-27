# 当前阶段约束（Mirror → Fantasy 迁移期）

> 适用：涉及网络、服务端入口、场景、协议或迁移任务时阅读。
> 来源：[Fantasy迁移计划](../fantasy-migration-plan.md) 的全局约束与任务总览，以及 [Fantasy联机迁移方案](../fantasy-migration-design.md)。
> 过期：T17 删除 Mirror 框架后重写本文件；T19 完成后整体复核或删除。

## 当前事实

- 目标架构：Unity `6000.3.6f1` 客户端（`Client/`）+ `.NET 10` 纯 C# 控制台服务端（`Server/Game.Server`），Fantasy-Next `1.0.5`；客户端与服务端之间只走 KCP，服务器之间 `innerPort` 用 TCP，不对客户端开放。
- 共享代码：`Shared/Runtime` 是 Unity 包 `com.fpsgame.shared`，服务端 `Game.Server.csproj` 直接编译同一份源码，只允许纯 C#。
- 协议：`Tools/Protocol/NetworkProtocol/Outer/*.proto` 是唯一来源，`Tools/Protocol/export.ps1` 一次导出到 `Client/Assets/Scripts/Fantasy/Generated` 与 `Server/Game.Server/Generated`，`Outer.Cache` 记录 OpCode 分配。
- 双轨现状：旧 Mirror 业务代码已在 T16 移除，`Client/Assets/Scripts` 仅保留 Fantasy 主链路（`Client/Assets/Scripts/Fantasy` + `Server/Game.Server`，主场景 `FantasyMain`、调试场景 `FantasyTest`）与资源演示工具（`BundleDownloader`、`Shared/Assets/AssetBundleManager`）；当前唯一关卡源为 `Client/Assets/Scenes/Levels/FantasyArena.unity`，客户端、服务端与导出器只使用双端 `FantasyArena.json`。`TestScene`、旧 `TestScene.json` 和 `Client/Assets/Mirror/**` 暂作 T17.2 回滚材料保留，均不参与当前运行时；构建设置为 `FantasyMain`（启用、第一）、`FantasyTest`（启用）、`TestScene`（禁用），`FantasyArena` 不加入构建。
- v1 范围：最多 16 人，逻辑 30 Hz、快照 20 Hz；保留走/跑、重力与贴地；不做跳跃、蹲伏、载具。

## 迁移进度

| 阶段 | 任务 | 状态 |
| --- | --- | --- |
| P0–P3 | T01–T12：目录拆分、共享包、协议导出、登录、移动预测、战斗、外观 | 已完成 |
| P4 | T13 账号登录、T14 敌人与 AI | 已完成 |
| P4 | T15 Fantasy 主场景完整对局（`FantasyMain` 为主入口） | 已完成 |
| P4 | T16 移除 Mirror 业务代码与场景引用 | 已完成 |
| P4 | T17 删除 Mirror 框架并全量回归 | 进行中：T17.1 关卡源已切换到 `FantasyArena` 并待完整验证/提交，T17.2 未开始 |
| P5 | T18 Linux 发布与部署、T19 16 人性能基线与验收 | 未开始 |

## 迁移期规则

- 不新增 Mirror 业务代码；新功能和修复走 Fantasy 链路。
- T17 之前不删除 `Client/Assets/Mirror` 框架目录；旧 Mirror 业务代码已在 T16 移除。
- 需要改协议时只改 `Tools/Protocol` 下的源并重新导出，不手改两端 `Generated/`。
- 迁移任务按 [Fantasy迁移计划](../fantasy-migration-plan.md) 的执行规则逐个推进，一次只做一个任务，开始前确认依赖任务已完成。
- 代理可以直接操作 Unity 编辑器完成安装包、程序集注册、建场景、导入、编译、AssetBundle 和出包；可脚本化的操作优先使用 `-batchmode -executeMethod`，不得仅因属于编辑器操作而等待用户。仅在需要账号或凭据、无法自动判断的视觉结果或编辑器异常无法安全恢复时请用户介入。
- 临时调试代码在提交前删除；不把调试开关、测试账号硬编码带进后续任务。

## 过期与复核

- T16 已完成（2026-12-21），双轨现状与迁移进度已更新；T17 完成后删除本文件的 Mirror 双轨内容，并同步删除入口文件硬约束第 4 条。
- T19 完成后复核本文件是否还有保留必要。
