# 当前阶段约束（T19 前）

> 适用：涉及网络、服务端入口、场景、协议或当前阶段边界时阅读。
> 来源：[项目架构与模块介绍](../architecture-overview.md)、[出包与发布流程](../Skills/build-and-release.md) 与 [服务端部署](../../Tools/deploy/README.md)。
> 过期：T19 完成后整体复核或删除。

## 当前事实

- 目标架构：Unity `6000.3.6f1` 客户端（`Client/`）+ `.NET 10` 纯 C# 控制台服务端（`Server/Game.Server`），Fantasy-Next `1.0.5`；客户端与服务端之间只走 KCP，服务器之间 `innerPort` 用 TCP，不对客户端开放。
- 共享代码：`Shared/Runtime` 是 Unity 包 `com.fpsgame.shared`，服务端 `Game.Server.csproj` 直接编译同一份源码，只允许纯 C#。
- 协议：`Tools/Protocol/NetworkProtocol/Outer/*.proto` 是唯一来源，`Tools/Protocol/export.ps1` 一次导出到 `Client/Assets/Scripts/Fantasy/Generated` 与 `Server/Game.Server/Generated`，`Outer.Cache` 记录 OpCode 分配。
- 当前链路：`Client/Assets/Scripts/Fantasy` + `Server/Game.Server` 是唯一联网实现，主场景为 `FantasyMain`、调试场景为 `FantasyTest`；客户端表现资源由 YooAsset `3.0.7` 的 `GameAssets` 包统一管理，`Content/ClientResourceService` 管应用级资源包，`Content/WorldAssetSet` 管单局句柄。当前唯一关卡源为 `Client/Assets/Scenes/Levels/FantasyArena.unity`，客户端读取 `Client/Assets/Resources/Levels/FantasyArena.json`，服务端读取 `Server/Game.Server/Data/Levels/FantasyArena.json`。Build Settings 只启用且依次列出 `FantasyMain`、`FantasyTest`，`FantasyArena` 不参与构建。
- 发布链路：Unity 出包面板生成 Windows 客户端、Android APK 和对应平台 YooAsset 资源；Android 当前只生成 APK，不生成 AAB。服务端由 `Tools/deploy/publish-server.ps1` 发布为 linux-x64 自包含目录与压缩包。生产配置使用 `${FPSGAME_OUTER_IP}`、监听 UDP 20000，TCP 10001 只绑定 `127.0.0.1`；systemd 通过 `/etc/fpsgame/server.env` 读取凭据，使用版本目录与 `/opt/fpsgame/current` 软链接部署和回滚。
- 客户端地址：游戏服务器地址默认读取 `Client/Assets/Fantasy/Resources/ClientNetworkConfig.asset` 的 `127.0.0.1:20000`，Windows 包可用 `-server host:port` 覆盖；资源地址读取 `ClientResourceConfig.asset`，编辑器使用模拟模式，Player 使用 HostPlayMode，远端目录按平台和兼容版本隔离。
- v1 范围：最多 16 人，逻辑 30 Hz、快照 20 Hz；保留走/跑、重力与贴地；不做跳跃、蹲伏、载具。

## 当前进度

| 项目 | 状态 |
| --- | --- |
| 联机架构迁移 T01–T18 | 已完成：Fantasy 客户端/服务端、旧链路清理、Linux 发布部署、云主机升级回滚与公网登录重连均已验收 |
| YooAsset 资源热更新与 Android APK | 已完成：统一 `GameAssets`、八项显式地址、运行时句柄、Windows/Android 资源构建和 APK 出包；人工验收已通过并归档 |
| T19 16 人性能基线与验收 | 未开始；需用户明确同意后再执行 |

## 架构约束

- 联网功能和修复只走 Fantasy 链路，不引入旧网络框架、旧场景或旧传输配置。
- 需要改协议时只改 `Tools/Protocol` 下的源并重新导出，不手改两端 `Generated/`。
- 服务端发布与部署只走 `Tools/deploy` 流程，不把 Unity 出包面板当作 Linux 服务端入口；真实 SSH 私钥、服务器地址、数据库连接串只留在本机或目标机环境文件。
- 代理可以直接操作 Unity 编辑器完成安装包、程序集注册、建场景、导入、编译、YooAsset 资源构建和出包；可脚本化的操作优先使用 `-batchmode -executeMethod`，不得仅因属于编辑器操作而等待用户。仅在需要账号或凭据、无法自动判断的视觉结果或编辑器异常无法安全恢复时请用户介入。
- 临时调试代码在提交前删除；不把调试开关、测试账号硬编码带进后续任务。

## T19 开始条件

- T19 未开始时不得预建机器人客户端、改变协议导出目标或加入验收脚本。
- 用户明确启动 T19 后，再建立机器人客户端并验证 1 个 Unity 客户端加 15 个机器人运行 5 分钟。
- 验收至少包含无断线、无异常日志、服务端 tick 平均偏差小于 10%，以及单客户端下行带宽不超过 25 KB/s；结果和原始日志摘录写入独立验收记录。

## 过期与复核

- T18 已于 2026-12-30 完成并通过云主机部署、升级回滚、Windows 客户端公网登录与断线重连验收。
- 当前停在 T19 前，不自动开始 T19。
- T19 完成后复核本文件是否还有保留必要。
