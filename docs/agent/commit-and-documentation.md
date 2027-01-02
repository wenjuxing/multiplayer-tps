# 提交与文档维护

> 适用：提交代码、发 PR、更新项目文档或 README 时阅读。
> 来源：原 `AGENTS.md` 的 Commit & Pull Request Guidelines、Documentation Updates、Resource and Configuration Notes 三节；提交信息格式按 2026-12-30 的项目要求调整。
> 复核（过期条件）：提交流程、文档入口或提交信息格式变化时更新本文档。

## 提交信息

- 使用固定格式：首行为 `feat：标题`、`refactor：标题` 或 `fixed：标题`，空一行后按 `1. 内容；`、`2. 内容；` 分点列出本次改动。
- 类型只能三选一：`feat` 表示新增功能，`refactor` 表示不改变预期行为的重构，`fixed` 表示缺陷修复；不写其他类型，也不在 `feat`、`refactor`、`fixed` 后追加 scope。
- 标题简短说明本次改动的结果；分点说明具体改了什么，按序编号并在每项末尾使用中文分号。只有一项时也从 `1.` 开始编号。
- 示例：

  ```text
  feat：支持按配置切换服务器地址

  1. 增加服务器地址配置入口；
  2. 登录时按当前配置建立连接；
  ```

- 一个提交只做一件事，无关改动分开提交。

## Pull Request

- 说明对玩家或技术的实际影响。
- 列出已做的验证。
- 标明改动涉及的场景或资源。
- 视觉或玩法改动附截图或复现步骤。
- 涉及 YooAsset、Collector、资源地址、网络或项目设置时明确标注。

## 文档更新

- 架构总览是 [项目架构与模块介绍](../architecture-overview.md)。新增模块或功能时，在同一改动中更新总览和受影响的 `docs/` 文档，保持模块职责、依赖和入口与实现一致。
- 项目改动时酌情更新根 [README.md](../../README.md)，保持项目简介、本地运行说明和文档链接最新。
- 出包和发布流程改动先改 [出包与发布流程](../Skills/build-and-release.md)，再改 `Tools/deploy/` 脚本，保持两边一致。
- 文档中的路径、IP、账号必须与当前实际环境一致；换服务器要同步更新。

## 资源与配置

- 不提交 Unity 生成目录和本地部署凭据，不要绕过 `.gitignore` 已有规则。
- 修改客户端资源热更新、Collector、显式地址或资源构建前先读 [YooAsset 接入指南](../yooasset-integration.md)，唯一资源包名保持 `GameAssets`。
