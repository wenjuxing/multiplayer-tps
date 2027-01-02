# 项目文档

本目录与 `Client/` 平级，存放**项目规范文档**。因为不在 `Client/Assets/` 下，Unity 不会导入它，
也不会被 AssetBundle / 出包流程带上。

## 索引

| 文档 | 用途 |
|---|---|
| [Skills/build-and-release.md](Skills/build-and-release.md) | Windows/Android APK 客户端出包、YooAsset 资源构建、服务端发布与当前发布边界 |
| [yooasset-integration.md](yooasset-integration.md) | YooAsset `3.0.7` 资源热更新、Collector、显式地址、单局句柄和平台资源构建 |
| [agent/coding-standards.md](agent/coding-standards.md) | C# 风格与命名、信任边界与防御、判断粒度、中文注释 |
| [agent/verification-and-testing.md](agent/verification-and-testing.md) | 默认验证三步、功能测试边界与选点、临时脚本清理 |
| [agent/change-brief.md](agent/change-brief.md) | 代码改动后的中文「变更导览」模板、架构图与评审要点约定 |
| [agent/commit-and-documentation.md](agent/commit-and-documentation.md) | 提交与 PR 规范、文档更新、资源与配置 |
| [agent/current-phase-constraints.md](agent/current-phase-constraints.md) | T19 前架构边界、阶段状态与过期条件 |

## 约定

- 仓库指令入口是根目录 [AGENTS.md](../AGENTS.md)（路由器，只放概览、常用命令、硬约束和专题索引）；`agent/` 下的专题文档按需阅读，不预先全部加载
- 出包/发布相关的流程改动，先改这里的文档，再改脚本（`Tools/deploy/`），保持两边一致
- 文档里出现的路径、IP、账号必须与当前实际环境一致；换了服务器要同步更新

## 常用入口

- **客户端出包**：Unity 菜单 **Tools → Multiplayer-TPS**（面板快捷键 **Ctrl+Shift+B**）生成 Windows 客户端、Android APK 和对应平台资源，详见 [Skills/build-and-release.md](Skills/build-and-release.md) 第 2 节
- **服务端发布**：运行 `Tools/deploy/publish-server.ps1` 生成 `Build/ServerLinux/` 与压缩包；SSH 部署、防火墙、日志和回滚见 [Tools/deploy/README.md](../Tools/deploy/README.md)
- **当前进度**：联机架构迁移 T01–T18 已完成并经发布验收，YooAsset 资源热更新与 Android APK 已完成实现、人工验收并归档；T19 性能基线与 16 人验收未开始，需用户明确同意后再执行。
