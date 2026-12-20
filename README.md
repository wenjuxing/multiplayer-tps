# MultiPlayer-TPS

MultiPlayer-TPS 是一个使用 Unity 6（`6000.3.6f1`）和 C# 开发的多人联机射击项目。项目正在从 Mirror 迁移到 Fantasy-Next：新链路为 Unity 客户端 + .NET 10 纯 C# 服务端，使用 Fantasy-Next 和 KCP 实现联机；旧 Mirror 链路仍在，待迁移任务 T16/T17 移除。功能包含角色运行时组装、移动与动画同步，以及由服务端处理的开火和伤害判定。构建目标为 Windows 客户端和 Linux 专用服务器。

## 本地体验

用 Unity 打开 [TestScene](Client/Assets/Scenes/TestScene.unity)，进入 Play Mode 后通过登录界面连接服务端；编辑器内仍可用 Mirror 面板启动 Host 调试。若本地尚未构建角色资源包，先运行 `Tools > Build AssetBundles`。启动 .NET 本地服务端可双击仓库根目录的 `server.bat`（读取用户环境变量 `FPSGAME_MYSQL`）。服务端需要数据库连接串与 `/etc/fpsgame/server-keys.json`，配置方式见 [部署说明](Tools/deploy/README.md)。

## 构建

通过 `Tools > FPSGame-Y1` 构建 Windows 客户端和 Linux Dedicated Server，产物分别位于 `Client/Build/WindowsClient` 和 `Client/Build/LinuxServer`。 [出包与发布流程](docs/Skills/build-and-release.md)

## 项目文档

- [Agent 指令入口（AGENTS.md）](AGENTS.md)
- [项目文档索引](docs/README.md)
- [项目架构与模块介绍](docs/architecture-overview.md)
- [角色生成与运行时组装](docs/character-runtime-assembly.md)
- [AI 行为树](docs/ai-behavior-tree.md)
- [敌人系统设计](docs/enemy-system-design.md)
- [出包与发布流程](docs/Skills/build-and-release.md)
- [Fantasy-Next 联机迁移方案](docs/fantasy-migration-design.md)
- [Fantasy-Next 迁移实施计划](docs/fantasy-migration-plan.md)
