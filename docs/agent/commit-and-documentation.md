# 提交与文档维护

> 适用：提交代码、发 PR、更新项目文档或 README 时阅读。
> 来源：原 `AGENTS.md` 的 Commit & Pull Request Guidelines、Documentation Updates、Resource and Configuration Notes 三节。
> 复核：流程或文档入口变化时更新本文档。

## 提交信息

- 简短、祈使句、说明动作，中文为主，可带 scope 前缀，例如 `feat(player): ...`、`chore: 忽略 StreamingAssets/PC 构建产物`。
- 一个提交只做一件事，无关改动分开提交；迁移任务按 [Fantasy迁移计划](../fantasy-migration-plan.md) 每个任务单独提交。

## Pull Request

- 说明对玩家或技术的实际影响。
- 列出已做的验证。
- 标明改动涉及的场景或资源。
- 视觉或玩法改动附截图或复现步骤。
- 涉及 AssetBundle、网络或项目设置时明确标注。

## 文档更新

- 架构总览是 [项目架构与模块介绍](../architecture-overview.md)。新增模块或功能时，在同一改动中更新总览和受影响的 `docs/` 文档，保持模块职责、依赖和入口与实现一致。
- 项目改动时酌情更新根 [README.md](../../README.md)，保持项目简介、本地运行说明和文档链接最新。
- 出包和发布流程改动先改 [出包与发布流程](../Skills/build-and-release.md)，再改 `Tools/deploy/` 脚本，保持两边一致。
- 文档中的路径、IP、账号必须与当前实际环境一致；换服务器要同步更新。

## 资源与配置

- 不提交 Unity 生成目录和本地部署凭据，不要绕过 `.gitignore` 已有规则。
- 修改 AssetBundle 加载前先读 [AB包管理器](../asset-bundle-manager.md)，包名与 `AssetBundleManager` 一致。
