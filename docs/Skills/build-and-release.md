---
name: 出包与发布流程
description: Multiplayer-TPS 的 Unity Windows/Android APK 客户端出包、YooAsset 资源构建、.NET 服务端发布、构建自检与当前发布边界。执行客户端出包、资源构建或服务端发布前先读本文件。
---

# 出包与发布标准流程（Multiplayer-TPS）

> **给 AI 的调用约定**
> 1. 用户提出出包、打包、资源构建或发布需求时，先读本文件。
> 2. Windows 和 Android APK 客户端由 Unity 出包，Linux 服务端由 `.NET publish` 发布，两条产物通道相互独立。
> 3. Android 当前只生成 APK，不生成 AAB。
> 4. 不引用已经删除的旧 AssetBundle、旧网络服务端端口、旧进程或 Unity Dedicated Server 发布步骤。

## 1. 当前关键事实

| 项 | 值 |
| --- | --- |
| Unity 版本 | **6000.3.6f1**，安装于 `D:\Class_Unity\6000.3.6f1` |
| 客户端目标 | **Windows 64 位 Player**、**Android APK** |
| 当前构建入口 | `Client/Assets/Scenes/FantasyMain.unity`（第 0 位）；调试入口 `FantasyTest.unity` |
| 关卡源 | `Client/Assets/Scenes/Levels/FantasyArena.unity`，只负责编辑与导出，不加入 Build Settings |
| 客户端关卡数据 | `Client/Assets/Resources/Levels/FantasyArena.json` 与 `Server/Game.Server/Data/Levels/FantasyArena.json` |
| 资源热更新 | YooAsset `3.0.7`，唯一资源包 `GameAssets`，规则见 [YooAsset 接入指南](../yooasset-integration.md) |
| 内置资源目录 | `Client/Assets/StreamingAssets/yoo/`，生成物，不提交 Git |
| 远端资源目录 | `Build/ResourceCDN/Windows64/dev/`、`Build/ResourceCDN/Android/0.1/` |
| Windows 客户端输出 | `Client/Build/WindowsClient/Multiplayer-TPS.exe` |
| Android 客户端输出 | `Client/Build/AndroidClient/Multiplayer-TPS.apk` |
| 客户端资源构建工具 | Unity 菜单 `Tools > Multiplayer-TPS` |
| 服务端发布 | `Tools/deploy/publish-server.ps1`，产出 `Build/ServerLinux/` 与 `Build/ServerLinux.tar.gz` |
| 服务端运行 | Linux x64 自包含 `Game.Server`，systemd 单进程，UDP 20000 |
| 联网技术 | Fantasy-Next `1.0.5` + KCP |
| 本地服务端 | 根目录 `server.bat`，读取环境变量 `FPSGAME_MYSQL` |
| 客户端网络配置 | `Client/Assets/Fantasy/Resources/ClientNetworkConfig.asset`，默认 `127.0.0.1:20000` |
| 客户端资源配置 | `Client/Assets/Fantasy/Resources/ClientResourceConfig.asset`，保存包名、兼容版本和主备资源主机 |
| 本地 CDN 服务 | `Tools/StartLocalHttpServer.bat`，从 `Build/ResourceCDN` 启动 HTTP 服务 |

## 2. 本地构建

### 2.1 YooAsset 资源

在 Unity 中打开 `Tools > Multiplayer-TPS`，输入业务资源版本后选择：

- `仅构建 Windows 资源`
- `仅构建 Android 资源`

也可以通过对应菜单入口执行资源构建：

```text
Tools > Multiplayer-TPS > 仅构建资源 (Windows)
Tools > Multiplayer-TPS > 仅构建资源 (Android)
```

资源构建会校验 Collector、八个显式地址和资源配置，生成：

- `Client/Assets/StreamingAssets/yoo/`：当前平台内置资源副本。
- `Build/ResourceCDN/Windows64/dev/`：Windows 远端资源。
- `Build/ResourceCDN/Android/0.1/`：Android 远端资源。

`StreamingAssets/yoo`、编辑器模拟缓存 `Client/Bundles`、`Client/Build` 和仓库根 `Build` 都是忽略目录，不提交 Git。

### 2.2 Windows 客户端出包

面板入口为 `Tools > Multiplayer-TPS`，快捷键 `Ctrl+Shift+B`。

| 功能 | 菜单 | 输出 |
| --- | --- | --- |
| Windows 客户端打包 | `打包客户端 (Windows)`，`Ctrl+Shift+C` | `Client/Build/WindowsClient/Multiplayer-TPS.exe` |

面板会按以下顺序执行：

1. 读取 Build Settings 的启用场景。
2. 切换到 Windows 64 位 Player 并设置 Player 子目标。
3. 检查残留 Windows 客户端进程。
4. 使用输入资源版本构建 Windows 资源并复制内置资源。
5. 构建 `Multiplayer-TPS.exe`。

### 2.3 Android APK 出包

面板入口为 `Tools > Multiplayer-TPS > 打包客户端 (Android APK)`。

输出固定为：

```text
Client/Build/AndroidClient/Multiplayer-TPS.apk
```

面板先构建 Android 资源并复制到 `StreamingAssets/yoo`，再切换到 Android Player 构建 APK。Android 出包强制关闭 App Bundle，当前不提供 AAB 入口。

Android 签名使用 Unity/PlayerSettings 现有配置，仓库不保存 keystore、密码或其他发布凭据。正式 Android 包使用 HTTPS 资源主机；实际域名配置在 `ClientResourceConfig.asset`，不写死在运行时代码中。

### 2.4 Linux 服务端发布

在仓库根目录执行：

```powershell
.\Tools\deploy\publish-server.ps1
```

脚本通过 `dotnet publish` 生成 `linux-x64`、Release、自包含的 `Build/ServerLinux/`，并打包为 `Build/ServerLinux.tar.gz`。产物包含服务端可执行文件、生产 `Fantasy.jsonc`、`Fantasy.schema.json`、关卡数据、启动脚本与 systemd 模板；不包含源码、凭据或 Unity 构建文件。

发布、首次安装、防火墙、日志与回滚步骤见 [Tools/deploy/README.md](../../Tools/deploy/README.md)。

## 3. 出包前检查

1. 确认没有残留的 `Multiplayer-TPS` Windows 客户端进程占用输出目录。
2. 确认 Build Settings 只启用且依次列出：

   ```text
   Assets/Scenes/FantasyMain.unity
   Assets/Scenes/FantasyTest.unity
   ```

3. 确认 `FantasyArena` 仅作为关卡源，不加入 Build Settings。
4. 若修改过关卡源，先执行 `Tools > Fantasy/Export Level Collision` 或批处理入口 `LevelCollisionExporter.ExportFantasyArenaBatch`，确认客户端 `Resources/Levels/FantasyArena.json` 与服务端 `Data/Levels/FantasyArena.json` 同步更新。
5. 检查 `ClientResourceConfig.asset` 的包名为 `GameAssets`、兼容版本为 `0.1`，当前目标平台主机可达。
6. 检查 `BundleCollectorSetting.asset` 存在且八个显式地址资源路径有效；不要在 `.meta` 中手工配置旧 AssetBundle 分包名。
7. 资源构建只需通过出包面板或资源菜单执行；Player 出包会自动先构建同平台资源。
8. 正式客户端验证使用非 Development 构建；需要更完整调试日志时才使用 Development Build。

## 4. 本地验证

### 4.1 编辑器和本机入口

1. 配置本地 `FPSGAME_MYSQL` 并运行 `server.bat`。
2. 服务端日志应包含：

   ```text
   Level FantasyArena loaded: boxes=1 capsules=0 spawn=(0,1,0)
   [World] simulation started
   Process:1 Startup Complete SceneCount:1
   ```

3. 在 Unity 中打开 `FantasyMain` 并按 Play。编辑器使用 YooAsset 模拟模式，不需要先执行资源构建。
4. 登录界面前应出现 `[Fantasy] Client started` 与 `[Resource] ready package=GameAssets ...`。
5. 检查 Console 没有 `error CS`、Missing Script、`[Resource]`、`[Hero]`、`[Enemy]`、`[Level]` 错误或未处理异常。

### 4.2 Windows Player 和本地资源服务

运行 Windows 包前，先保证资源构建输出存在于 `Build/ResourceCDN`，再运行：

```powershell
.\Tools\StartLocalHttpServer.bat
```

Windows 包默认访问 `ClientResourceConfig.asset` 中配置的本地 Windows 资源主机。资源检查或下载失败时客户端停留在启动错误界面并显示重试入口，不显示登录表单。

连接部署游戏服务器时直接运行：

```powershell
.\Multiplayer-TPS.exe -server <host>:20000
```

命令行地址只影响游戏服务器连接，首次登录和断线重连都复用该地址；没有参数时读取 `ClientNetworkConfig.asset` 的默认值。

### 4.3 人工联机验收

需要人工玩法验收时：

1. 同时启动本地服务端、Unity 编辑器客户端和 Windows 构建客户端。
2. 完成登录、移动、射击、击杀敌人、受到伤害、阵亡与复活。
3. 从 Windows 客户端执行一次断线重连。
4. 检查角色、敌人、准星、命中标记和开火特效资源正常，清理后无残留对象或资源异常。
5. Android 真机、真实 HTTPS 下载和商店发布检查按用户明确要求单独执行。

十分钟稳定性、16 人容量和性能基线将在用户明确启动 T19 后单独验收，不在本文件当前范围内。

## 5. 当前发布边界

- 服务端唯一发布路径是 `Tools/deploy/publish-server.ps1` 生成的 `.NET` 自包含产物。
- Unity 出包面板负责 Windows 客户端、Android APK 和双平台资源构建，不生成 Linux 服务端或 AAB。
- Windows 与 Android 资源必须分别构建，不能混用平台 AssetBundle。
- 部署服务器按 [Tools/deploy/README.md](../../Tools/deploy/README.md) 使用 `/etc/fpsgame/server.env` 提供 `FPSGAME_OUTER_IP` 与 `FPSGAME_MYSQL`，真值不进入仓库或发布包。
- 远端部署使用独立版本目录和 `/opt/fpsgame/current` 软链接，只放行 UDP 20000；TCP 10001 仅绑定本机。
- 不提交 `Client/Bundles/`、`Client/Build/`、`Build/`、`Client/Assets/StreamingAssets/yoo/`、`Client/Library/`、`Client/Temp/`、`Client/Logs/`、本地部署凭据或私钥。
