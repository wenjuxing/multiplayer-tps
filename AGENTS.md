# AGENTS.md

本文件是仓库指令的入口（路由器）：只放项目概览、常用命令、硬约束和专题索引。详细规则在 `docs/` 的专题文档里，按需阅读，不要预先全部加载。

## 项目概览

- 多人联机 FPS：Unity 6（`6000.3.6f1`）客户端（`Client/`）+ .NET 10（`net10.0`）纯 C# 服务端（`Server/Game.Server`），使用 Fantasy-Next `1.0.5` 和 KCP。
- 双端共享纯 C# 代码在 `Shared/Runtime`（Unity 包 `com.fpsgame.shared`，服务端直接编译同一份源码）。协议单一来源 `Tools/Protocol`，由 `Tools/Protocol/export.ps1` 导出到两端 `Generated/`。
- 联机链路使用 Fantasy-Next：`Client/Assets/Scripts/Fantasy` + `Server/Game.Server` 是唯一联网实现，具备 Windows 客户端、Android APK 与 Linux 服务端发布部署流程；客户端表现资源由 YooAsset `3.0.7` 的 `GameAssets` 包管理。T19 16 人性能基线与验收尚未开始，需用户明确同意后再执行。阶段细节见 [当前阶段约束](docs/agent/current-phase-constraints.md)。
- 架构总览：[项目架构与模块介绍](docs/architecture-overview.md)。

## 快速开始

- **编辑器**：用 Unity `6000.3.6f1` 打开 `Client/`，进入 `Client/Assets/Scenes/FantasyMain.unity` 按 Play；调试场景为 `FantasyTest.unity`，编辑器资源使用 YooAsset 模拟模式；当前关卡源为 `Scenes/Levels/FantasyArena.unity`。
- **本地服务端**：双击根目录 `server.bat`（等价于 `dotnet run --project Server\Game.Server\Game.Server.csproj -c Debug`）；需要环境变量 `FPSGAME_MYSQL`，缺失时服务端仍可启动，但登录返回「服务暂不可用」。
- **服务端构建**：`dotnet build Server/Game.Server`。
- **资源构建**：Unity 菜单 `Tools > Multiplayer-TPS` 提供 Windows/Android 资源构建，内置资源输出到 `Client/Assets/StreamingAssets/yoo/`，远端资源输出到 `Build/ResourceCDN/`。
- **客户端出包**：Unity 菜单 `Tools > Multiplayer-TPS`（面板快捷键 `Ctrl+Shift+B`），Windows 包输出 `Client/Build/WindowsClient`，Android APK 输出 `Client/Build/AndroidClient/Multiplayer-TPS.apk`；当前不生成 AAB。
- **服务端发布**：运行 `.\Tools\deploy\publish-server.ps1`，输出 `Build/ServerLinux/` 与 `Build/ServerLinux.tar.gz`；Linux 部署、防火墙和回滚见 [Tools/deploy/README.md](Tools/deploy/README.md)。
- **连接部署服务器**：Windows 包可运行 `Multiplayer-TPS.exe -server <host>:20000` 覆盖默认地址，无需重新出包。
- **发布流程**：本地出包与发布边界见 [出包与发布流程](docs/Skills/build-and-release.md)。
- **协议导出**：`powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Protocol/export.ps1`。
- **脚本化构建**：`Unity.exe -batchmode -quit -projectPath Client -executeMethod <namespace.method> -logFile <path>`。

## 硬约束

每次任务都适用，违反即视为事故（共 13 条，上限 15 条）。

1. 服务端 `Server/Game.Server` 只引用 BCL、NuGet 包和 `Shared/`，禁止引用 `UnityEngine`、`UnityEditor`。
2. `Shared/Runtime` 必须是纯 C#，不出现 `UnityEngine`、`Fantasy` 或平台 API。
3. 协议只写在 `Tools/Protocol/NetworkProtocol`；两端 `Generated/` 禁止手改，必须使用同一次导出的结果。
4. 验证 = 编译通过 + 正常入口启动 + 日志无异常；不主动创建或运行任何功能测试（自动化测试、手工玩法检查、多人验收），除非用户明确要求。
5. 交付前删除本任务的临时测试、验证脚本及其 Unity `.meta`。
6. 新建或生成的项目脚本必须写中文注释，细则见 [编码规范](docs/agent/coding-standards.md)。
7. 完成代码改动后，最终回复必须按模板输出「变更导览」，见 [变更导览](docs/agent/change-brief.md)。
8. 修改客户端资源热更新、Collector、显式地址或资源构建前先读 [YooAsset 接入指南](docs/yooasset-integration.md)，唯一资源包名保持 `GameAssets`。
9. 不提交 Unity 生成目录（`Library/`、`Temp/`、`Logs/`、`Build/` 等）和本地部署凭据。
10. 新增推测性防御分支前，先说明触发条件、后果和额外复杂度并征得用户同意。
11. 出包、发布、回滚、切服按 [出包与发布流程](docs/Skills/build-and-release.md) 执行，不凭记忆。
12. 新增模块或功能时，同步更新 [项目架构与模块介绍](docs/architecture-overview.md) 和受影响的 `docs/` 文档。
13. 代理可以直接操作 Unity 编辑器；脚本化操作优先使用 `-batchmode -executeMethod`，不得仅因属于编辑器操作而改为等待用户完成。

## 专题文档

任务涉及对应主题时再读。

| 文档 | 何时读 |
| --- | --- |
| [编码规范](docs/agent/coding-standards.md) | 写或改任何 C# 代码前 |
| [验证与测试](docs/agent/verification-and-testing.md) | 交付代码改动前 |
| [变更导览](docs/agent/change-brief.md) | 代码改动后的最终回复 |
| [提交与文档维护](docs/agent/commit-and-documentation.md) | 提交、发 PR、更新文档时 |
| [当前阶段约束](docs/agent/current-phase-constraints.md) | 涉及网络、服务端入口、场景或当前阶段边界时 |
| [项目架构与模块介绍](docs/architecture-overview.md) | 找代码入口、加模块、确认模块依赖时 |
| [YooAsset 接入指南](docs/yooasset-integration.md) | 改客户端资源热更新、Collector、地址或资源构建时 |
| [Tools/deploy/README.md](Tools/deploy/README.md) | 执行服务端发布、Linux 部署、防火墙配置、日志查看、升级或回滚时 |

## 维护本文件

- 新规则先写进对应专题文档，并标明来源与过期条件；只有每次任务都适用、或违反即出事故的规则才进入「硬约束」，硬约束总数不超过 15 条。硬约束放在专题索引之前，不要埋到文件中部。
- 通用技能（`.agents/skills/`）或工具默认习惯与本文件或专题文档冲突时，以项目指令为准。
- 每个阶段或大版本前审计一次：删除过期规则、去重、核对矛盾。
