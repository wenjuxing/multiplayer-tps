# MultiPlayer-TPS

MultiPlayer-TPS 是一个使用 Unity 6（`6000.3.6f1`）和 C# 开发的多人联机射击项目。客户端为 Unity 工程，服务端为 .NET 10 纯 C# 控制台程序，通过 Fantasy-Next `1.0.5` 与 KCP 通信：服务端权威模拟并下发快照，客户端负责输入采样、本地预测、远端插值与表现，协议由 `Tools/Protocol` 统一导出。功能包含角色与敌人外观装配、移动与动画同步，以及由服务端处理的开火、伤害与敌人 AI。构建目标为 Windows 客户端和 Linux 专用服务器。

## 本地体验

用 Unity 打开 [FantasyMain](Client/Assets/Scenes/FantasyMain.unity)，进入 Play Mode 后通过登录面板连接本地服务端；[FantasyTest](Client/Assets/Scenes/FantasyTest.unity) 为同内容调试场景。若本地尚未构建角色资源包，先运行 `Tools > Build AssetBundles`。启动 .NET 本地服务端可双击仓库根目录 `server.bat`（读取用户环境变量 `FPSGAME_MYSQL`；缺失时服务端仍可启动，但登录返回“服务暂不可用”）。客户端默认连接 `127.0.0.1:20000`；Windows 包可运行 `FPSGame-Y1.exe -server <host>:20000` 连接部署服务器，无需重新出包。当前关卡数据源为 [FantasyArena](Client/Assets/Scenes/Levels/FantasyArena.unity)。架构与模块说明见 [项目架构与模块介绍](docs/architecture-overview.md)。

## 构建

Windows 客户端通过 Unity 菜单 `Tools > FPSGame-Y1` 构建，输出位于 `Client/Build/WindowsClient`。Linux 服务端运行 `.\Tools\deploy\publish-server.ps1` 发布为 `.NET` 自包含产物，输出位于 `Build/ServerLinux` 与 `Build/ServerLinux.tar.gz`。 [出包与发布流程](docs/Skills/build-and-release.md) · [服务端部署](Tools/deploy/README.md)

## 项目文档

- [Agent 指令入口（AGENTS.md）](AGENTS.md)
- [项目文档索引](docs/README.md)
- [项目架构与模块介绍](docs/architecture-overview.md)
- [AB包管理器](docs/asset-bundle-manager.md)
- [出包与发布流程](docs/Skills/build-and-release.md)
- [Fantasy-Next 联机迁移方案](docs/fantasy-migration-design.md)
- [Fantasy-Next 迁移实施计划](docs/fantasy-migration-plan.md)
