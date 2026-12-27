---
name: 出包与发布流程
description: FPSGame-Y1 的 Unity 本地出包、构建自检和当前发布边界。执行 Windows 客户端、Linux Dedicated Server 或 AssetBundle 构建前先读本文件。
---

# 出包与发布标准流程（FPSGame-Y1）

> **给 AI 的调用约定**
> 1. 用户提出出包、打包或发布需求时，先读本文件。
> 2. 当前只写明本地产出与验收；Fantasy-Next Linux 远端发布将在 T18 建立。
> 3. 不引用已经删除的旧网络服务端端口、旧进程或旧发布步骤。

## 1. 当前关键事实

| 项 | 值 |
| --- | --- |
| Unity 版本 | **6000.3.6f1**，安装于 `D:\Class_Unity\6000.3.6f1` |
| 服务端目标 | Build Profiles → **Linux Server**；Scripting Backend **Mono** |
| 客户端目标 | **Windows 64 位 Player** |
| 当前构建入口 | `Client/Assets/Scenes/FantasyMain.unity`（第 0 位）；调试入口 `FantasyTest.unity` |
| 关卡源 | `Client/Assets/Scenes/Levels/FantasyArena.unity`，只负责编辑与导出，不加入 Build Settings |
| 服务端输出目录 | `Client\Build\LinuxServer\`，固定文件名 `FPSGame-Y1.x86_64` |
| 客户端输出目录 | `Client\Build\WindowsClient\`，固定文件名 `FPSGame-Y1.exe` |
| 联网技术 | Fantasy-Next `1.0.5` + KCP；本地服务端使用 UDP 20000 |
| 本地服务端 | 根目录 `server.bat`，读取环境变量 `FPSGAME_MYSQL` |
| 客户端地址 | 当前在 `FantasyBootstrap` 固定连接 `127.0.0.1:20000` |
| 出包工具 | Unity 菜单 **Tools → FPSGame-Y1** |

## 2. 本地构建

### 2.1 AssetBundle

在 Unity 中执行 `Tools > Build AssetBundles`，或运行批处理方法 `BuildAssetBundles.Build`。

产物写入 `Client/Assets/StreamingAssets/PC/`，该目录属于 Unity 忽略产物，不提交 Git。

### 2.2 出包面板

面板入口为 `Tools > FPSGame-Y1`，快捷键 `Ctrl+Shift+B`。

| 功能 | 菜单 | 输出 |
| --- | --- | --- |
| 客户端打包 | `打包客户端 (Windows)`，`Ctrl+Shift+C` | `Client/Build/WindowsClient/FPSGame-Y1.exe` |
| 服务端打包 | `打包服务端 (Linux Server)`，`Ctrl+Shift+S` | `Client/Build/LinuxServer/FPSGame-Y1.x86_64` |
| 双端出包 | `双端同时出包`，`Ctrl+Shift+D` | 先 Linux Server，再 Windows Client |

面板负责：

- 从 Build Settings 读取启用场景，并显示启动场景。
- 切换目标平台后重新设置 Standalone Player 或 Server 子目标。
- 检查并结束仍占用输出文件的 `FPSGame-Y1` 进程。
- 输出构建结果、错误数、警告数、大小和输出路径。

面板不提供服务端地址切换。本地客户端当前固定连接 `127.0.0.1:20000`，远端地址配置属于 T18 范围。

## 3. 出包前检查

1. 确认没有残留的 `FPSGame-Y1` 客户端进程占用输出目录。
2. 确认 Build Settings 只启用且依次列出：

   ```text
   Assets/Scenes/FantasyMain.unity
   Assets/Scenes/FantasyTest.unity
   ```

3. 确认 `FantasyArena` 仅作为关卡源，不加入 Build Settings。
4. 若修改过关卡源，先执行 `Tools > Fantasy/Export Level Collision` 或批处理入口 `LevelCollisionExporter.ExportFantasyArenaBatch`，确认双端 `FantasyArena.json` 已更新。
5. 若修改过角色、敌人或武器资源，先重新构建 AssetBundle。
6. 正式验证使用非 Development 客户端；需要更完整调试日志时才使用 Development Build。

## 4. 本地验证

### 4.1 正常入口

1. 配置本地 `FPSGAME_MYSQL` 并运行 `server.bat`。
2. 服务端日志应包含：

   ```text
   Level FantasyArena loaded: boxes=1 capsules=0 spawn=(0,1,0)
   [World] simulation started
   Process:1 Startup Complete SceneCount:1
   ```

3. 运行 `Tools > FPSGame-Y1 > 打包客户端 (Windows)` 生成 Windows 客户端。
4. 启动构建产物，确认日志出现 `[Fantasy] Client started`。
5. 检查服务端和客户端日志没有 `error CS`、Missing Script、关卡加载失败或未处理异常。

### 4.2 人工联机验收

需要人工玩法验收时：

1. 同时启动本地服务端、Unity 编辑器客户端和 Windows 构建客户端。
2. 完成登录、移动、射击、击杀敌人、受到伤害、阵亡与复活。
3. 从 Windows 客户端执行一次断线重连。
4. 确认两端没有资源缺失、残留对象或持续异常。

十分钟稳定性、16 人容量和发布性能基线属于 T19，不在本文件当前范围内。

## 5. 当前发布边界

- T17 只完成 Fantasy 联网迁移与旧网络清理，不实现新的远端部署。
- T18 将建立 Fantasy-Next Linux 服务的自包含发布、服务器目录、服务管理、地址配置、防火墙和回滚流程。
- 在 T18 完成前，不把 `Tools/deploy` 中的旧发布脚本当作当前服务端的标准流程。
- 不提交 `Client/Build/`、`Client/Library/`、`Client/Temp/`、`Client/Logs/`、本地部署凭据或私钥。
