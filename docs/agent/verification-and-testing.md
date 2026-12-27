# 验证与测试

> 适用：准备交付代码改动前阅读。
> 来源：原 `AGENTS.md` 的 Testing Guidelines，以及 `openspec/config.yaml` 的 context 说明。
> 复核：验证口径变化时先改本文档，再同步 `openspec/config.yaml` 中的一行指引。

## 默认验证（代码改动必做）

- 确认编译通过：Unity 侧看 Console 无编译错误；服务端执行 `dotnet build Server/Game.Server`。
- 启动正常入口（Unity 编辑器 Play、`server.bat` 等），确认没有运行时错误或异常。
- 在 Unity Console 或服务端日志中检查报错与异常。
- 代理可以直接操作 Unity 编辑器执行项目导入、编译、场景操作和打包；可脚本化的步骤优先使用 `Unity.exe -batchmode -executeMethod`，不因属于编辑器操作而默认等待用户。

## 功能测试的边界

- 创建或执行功能测试需要用户明确请求，包括自动化测试（Unity Test Runner）、手工玩法场景和多联机验收。
- OpenSpec 任务中，把未经请求的功能检查写成 `Manual acceptance` 下的普通条目，不计入任务进度；只有明确要求的测试才用受跟踪的测试任务。
- 用户明确要求时，Unity 编辑器内用 `Window > General > Test Runner` 运行指定的 EditMode 或 PlayMode 测试。

## 功能测试的选点

- 按可观察行为选点，优先覆盖行为变化和已知回归风险。
- 多个条件产生相同结果时，通常选一个代表用例。
- 保留验收场景供人工复查。

## 临时脚本清理

- 交付已完成的任务前，删除为该任务创建的临时测试、验证脚本及其 Unity `.meta` 文件。
- 保留项目已有测试和用户明确要求作为交付物的永久测试。
