# 当前阶段约束（T18 已完成，T19 前）

> 适用：涉及网络、服务端入口、场景、协议或迁移任务时阅读。
> 来源：[Fantasy迁移计划](../fantasy-migration-plan.md) 的全局约束与任务总览，以及 [Fantasy联机迁移方案](../fantasy-migration-design.md)。
> 过期：T19 完成后整体复核或删除。

## 当前事实

- 目标架构：Unity `6000.3.6f1` 客户端（`Client/`）+ `.NET 10` 纯 C# 控制台服务端（`Server/Game.Server`），Fantasy-Next `1.0.5`；客户端与服务端之间只走 KCP，服务器之间 `innerPort` 用 TCP，不对客户端开放。
- 共享代码：`Shared/Runtime` 是 Unity 包 `com.fpsgame.shared`，服务端 `Game.Server.csproj` 直接编译同一份源码，只允许纯 C#。
- 协议：`Tools/Protocol/NetworkProtocol/Outer/*.proto` 是唯一来源，`Tools/Protocol/export.ps1` 一次导出到 `Client/Assets/Scripts/Fantasy/Generated` 与 `Server/Game.Server/Generated`，`Outer.Cache` 记录 OpCode 分配。
- 当前链路：`Client/Assets/Scripts/Fantasy` + `Server/Game.Server` 是唯一联网实现，主场景为 `FantasyMain`、调试场景为 `FantasyTest`；资源演示工具（`BundleDownloader`、`Shared/Assets/AssetBundleManager`）保留。当前唯一关卡源为 `Client/Assets/Scenes/Levels/FantasyArena.unity`，客户端、服务端与导出器只使用双端 `FantasyArena.json`。Mirror 框架、模板、旧 `TestScene` 与旧 `TestScene.json` 已在本轮清理；Build Settings 只启用且依次列出 `FantasyMain`、`FantasyTest`，`FantasyArena` 不参与构建。
- 发布链路：Unity 出包面板只生成 Windows 客户端；服务端由 `Tools/deploy/publish-server.ps1` 发布为 linux-x64 自包含目录与压缩包。生产配置使用 `${FPSGAME_OUTER_IP}`、监听 UDP 20000，TCP 10001 只绑定 `127.0.0.1`；systemd 通过 `/etc/fpsgame/server.env` 读取凭据，使用版本目录与 `/opt/fpsgame/current` 软链接部署和回滚。
- 客户端地址：默认读取 `Client/Assets/Fantasy/Resources/ClientNetworkConfig.asset` 的 `127.0.0.1:20000`；Windows 包可用 `-server host:port` 覆盖，首次登录与断线重连复用同一解析结果。
- v1 范围：最多 16 人，逻辑 30 Hz、快照 20 Hz；保留走/跑、重力与贴地；不做跳跃、蹲伏、载具。

## 迁移进度

| 阶段 | 任务 | 状态 |
| --- | --- | --- |
| P0–P3 | T01–T12：目录拆分、共享包、协议导出、登录、移动预测、战斗、外观 | 已完成 |
| P4 | T13 账号登录、T14 敌人与 AI | 已完成 |
| P4 | T15 Fantasy 主场景完整对局（`FantasyMain` 为主入口） | 已完成 |
| P4 | T16 移除 Mirror 业务代码与场景引用 | 已完成 |
| P4 | T17 删除 Mirror 框架并全量回归 | 已完成：T17.1 与 T17.2 均通过验收，T17.2 候选为 `90369af` |
| P5 | T18 Linux 发布与部署流程 | 已完成：发布、目标云主机部署、升级回滚、systemd 停启、Windows 公网登录与断线重连均通过验收 |
| P5 | T19 16 人性能基线与验收 | 未开始；下一任务，需用户明确同意后再执行 |

## 迁移期规则

- 联网功能和修复只走 Fantasy 链路，不恢复或新增旧 Mirror 代码与资源。
- 需要改协议时只改 `Tools/Protocol` 下的源并重新导出，不手改两端 `Generated/`。
- 迁移任务按 [Fantasy迁移计划](../fantasy-migration-plan.md) 的执行规则逐个推进，一次只做一个任务，开始前确认依赖任务已完成。
- 服务端发布与部署只走 `Tools/deploy` 流程，不把 Unity 出包面板当作 Linux 服务端入口；真实 SSH 私钥、服务器地址、数据库连接串只留在本机或目标机环境文件。
- 代理可以直接操作 Unity 编辑器完成安装包、程序集注册、建场景、导入、编译、AssetBundle 和出包；可脚本化的操作优先使用 `-batchmode -executeMethod`，不得仅因属于编辑器操作而等待用户。仅在需要账号或凭据、无法自动判断的视觉结果或编辑器异常无法安全恢复时请用户介入。
- 临时调试代码在提交前删除；不把调试开关、测试账号硬编码带进后续任务。

## 过期与复核

- T17 已于 2026-12-27 完成并验收（验证候选 `90369af`）。
- T18 已于 2026-12-30 完成并通过云主机部署、升级回滚、Windows 客户端公网登录与断线重连验收；当前停在 T19 前，不自动开始 T19。
- T19 完成后复核本文件是否还有保留必要。
