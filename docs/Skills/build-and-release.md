---
name: 出包与发布流程
description: Multiplayer-TPS 的 Unity Windows 客户端出包、.NET 服务端发布、构建自检与当前发布边界。执行客户端出包、服务端发布或 AssetBundle 构建前先读本文件。
---

# 出包与发布标准流程（Multiplayer-TPS）

> **给 AI 的调用约定**
> 1. 用户提出出包、打包或发布需求时，先读本文件。
> 2. Windows 客户端由 Unity 出包，Linux 服务端由 `.NET publish` 发布，两条产物通道相互独立。
> 3. 不引用已经删除的旧网络服务端端口、旧进程或 Unity Dedicated Server 发布步骤。

## 1. 当前关键事实

| 项 | 值 |
| --- | --- |
| Unity 版本 | **6000.3.6f1**，安装于 `D:\Class_Unity\6000.3.6f1` |
| 客户端目标 | **Windows 64 位 Player** |
| 当前构建入口 | `Client/Assets/Scenes/FantasyMain.unity`（第 0 位）；调试入口 `FantasyTest.unity` |
| 关卡源 | `Client/Assets/Scenes/Levels/FantasyArena.unity`，只负责编辑与导出，不加入 Build Settings |
| 客户端输出目录 | `Client\Build\WindowsClient\`，固定文件名 `Multiplayer-TPS.exe` |
| 服务端发布 | `Tools/deploy/publish-server.ps1`，产出 `Build\ServerLinux\` 与 `Build\ServerLinux.tar.gz` |
| 服务端运行 | Linux x64 自包含 `Game.Server`，systemd 单进程，UDP 20000 |
| 联网技术 | Fantasy-Next `1.0.5` + KCP |
| 本地服务端 | 根目录 `server.bat`，读取环境变量 `FPSGAME_MYSQL` |
| 客户端地址 | 默认取 `Client/Assets/Fantasy/Resources/ClientNetworkConfig.asset`（`127.0.0.1:20000`）；Windows 包可用 `-server host:port` 覆盖，无需重新出包 |
| 客户端出包工具 | Unity 菜单 **Tools → Multiplayer-TPS** |

## 2. 本地构建

### 2.1 AssetBundle

在 Unity 中执行 `Tools > Build AssetBundles`，或运行批处理方法 `BuildAssetBundles.Build`。

产物写入 `Client/Assets/StreamingAssets/PC/`，该目录属于 Unity 忽略产物，不提交 Git。

### 2.2 Windows 客户端出包

面板入口为 `Tools > Multiplayer-TPS`，快捷键 `Ctrl+Shift+B`。

| 功能 | 菜单 | 输出 |
| --- | --- | --- |
| 客户端打包 | `打包客户端 (Windows)`，`Ctrl+Shift+C` | `Client/Build/WindowsClient/Multiplayer-TPS.exe` |

面板负责：

- 从 Build Settings 读取启用场景，并显示启动场景。
- 切换到 Windows 64 位 Player 目标并设置 Player 子目标。
- 检查并结束仍占用输出文件的 `Multiplayer-TPS` 进程。
- 输出构建结果、错误数、警告数、大小和输出路径。

面板不再提供 Unity Linux Server、双端出包或服务端地址切换。

### 2.3 Linux 服务端发布

在仓库根目录执行：

```powershell
.\Tools\deploy\publish-server.ps1
```

脚本通过 `dotnet publish` 生成 `linux-x64`、Release、自包含的 `Build/ServerLinux/`，并打包为 `Build/ServerLinux.tar.gz`。产物包含服务端可执行文件、生产 `Fantasy.jsonc`、`Fantasy.schema.json`、关卡数据、启动脚本与 systemd 模板；不包含源码、凭据或 Unity 构建文件。

发布、首次安装、防火墙、日志与回滚步骤见 [Tools/deploy/README.md](../../Tools/deploy/README.md)。

## 3. 出包前检查

1. 确认没有残留的 `Multiplayer-TPS` 客户端进程占用输出目录。
2. 确认 Build Settings 只启用且依次列出：

   ```text
   Assets/Scenes/FantasyMain.unity
   Assets/Scenes/FantasyTest.unity
   ```

3. 确认 `FantasyArena` 仅作为关卡源，不加入 Build Settings。
4. 若修改过关卡源，先执行 `Tools > Fantasy/Export Level Collision` 或批处理入口 `LevelCollisionExporter.ExportFantasyArenaBatch`，确认双端 `FantasyArena.json` 已更新。
5. 若修改过角色、敌人或武器资源，先重新构建 AssetBundle。
6. 正式客户端验证使用非 Development 构建；需要更完整调试日志时才使用 Development Build。

## 4. 本地验证

### 4.1 正常入口

1. 配置本地 `FPSGAME_MYSQL` 并运行 `server.bat`。
2. 服务端日志应包含：

   ```text
   Level FantasyArena loaded: boxes=1 capsules=0 spawn=(0,1,0)
   [World] simulation started
   Process:1 Startup Complete SceneCount:1
   ```

3. 运行 `Tools > Multiplayer-TPS > 打包客户端 (Windows)` 生成 Windows 客户端。
4. 启动构建产物，确认日志出现 `[Fantasy] Client started` 与解析后的 `[Fantasy] Server endpoint ...`。
5. 检查服务端和客户端日志没有 `error CS`、Missing Script、关卡加载失败或未处理异常。

连接部署服务器时直接运行：

```powershell
.\Multiplayer-TPS.exe -server <host>:20000
```

命令行地址只影响本次启动，首次登录和断线重连都复用该地址；没有参数时读取 `ClientNetworkConfig.asset` 的默认值。

### 4.2 人工联机验收

需要人工玩法验收时：

1. 同时启动本地服务端、Unity 编辑器客户端和 Windows 构建客户端。
2. 完成登录、移动、射击、击杀敌人、受到伤害、阵亡与复活。
3. 从 Windows 客户端执行一次断线重连。
4. 确认两端没有资源缺失、残留对象或持续异常。

十分钟稳定性、16 人容量和性能基线将在用户明确启动 T19 后单独验收，不在本文件当前范围内。

## 5. 当前发布边界

- 服务端唯一发布路径是 `Tools/deploy/publish-server.ps1` 生成的 `.NET` 自包含产物。
- Unity 出包面板只负责 Windows 客户端，不生成 Linux 专用服务端。
- 部署服务器按 [Tools/deploy/README.md](../../Tools/deploy/README.md) 使用 `/etc/fpsgame/server.env` 提供 `FPSGAME_OUTER_IP` 与 `FPSGAME_MYSQL`，真值不进入仓库或发布包。
- 远端部署使用独立版本目录和 `/opt/fpsgame/current` 软链接，只放行 UDP 20000；TCP 10001 仅绑定本机。
- 不提交 `Client/Build/`、`Build/`、`Client/Library/`、`Client/Temp/`、`Client/Logs/`、本地部署凭据或私钥。
