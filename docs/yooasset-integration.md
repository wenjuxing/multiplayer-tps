# YooAsset 接入指南

> 适用：客户端资源热更新接入、Windows 开发测试包构建、Android 正式包构建。
>
> 状态：待实施。
>
> 基线：Unity `6000.3.6f1`，YooAsset `3.0.7`。

## 1. 接入目标

本次接入只使用 YooAsset 管理客户端可更新的表现资源。接入完成后，Fantasy 客户端不再保留手工 AssetBundle 构建、手工分包、旧下载演示或第二套资源加载代码。

Windows 开发测试包与 Android 正式包共用同一套资源源码、Collector 规则和运行时代码。两个平台分别生成自己的 AssetBundle，不能混用平台产物。

固定设计如下：

- 只创建一个 YooAsset 资源包，名称为 `GameAssets`。
- 只有 `ClientResourceService` 管理 YooAsset 初始化、版本检查、清单和下载。
- 只有 `WorldAssetSet` 持有单局游戏的资源句柄。
- 表现层只读取已经加载的类型化资源，不直接调用 YooAsset。
- 编辑器使用 `EditorSimulateMode`，Windows 和 Android 包使用 `HostPlayMode`。
- 资源更新只在应用启动阶段执行，不在对局或断线重连中切换版本。

## 2. 资源边界

### 2.1 YooAsset 管理的表现资源

YooAsset 收集 `Client/Assets/GameAssets` 下的角色、敌人、武器、动画、材质、特效和 UI 资源。

以下当前位于 `Resources` 的表现资源要迁入 `GameAssets`：

- `Client/Assets/Fantasy/Resources/ShotEffect.prefab`
- `Client/Assets/Fantasy/Resources/CapsuleBase.mat`
- `Client/Assets/Resources/Icon/crosshair-022.png`

`ShotEffectBase.mat` 作为 `ShotEffect.prefab` 的依赖一起收集，不设置独立加载地址。

### 2.2 保持内置的资源

以下内容不交给 YooAsset 热更新：

- `ClientNetworkConfig.asset`。启动时读取，客户端资源系统初始化前就需要使用。
- `Client/Assets/Fantasy/Resources/ClientResourceConfig.asset`。保存资源包名称和远端资源地址。
- `FantasyArena.json`。该文件定义客户端预测与服务端共用的碰撞和出生点，客户端独立热更新会造成双端数据不一致。
- 场景、脚本、协议、`Shared/Runtime` 和客户端基础配置。

把客户端关卡 JSON 从 `Client/Assets/StreamingAssets/Levels` 移到 `Client/Assets/Resources/Levels`。运行时使用 `Resources.Load<TextAsset>` 读取，避免 Android 不能通过普通文件路径读取 APK 内文件。

`LevelCollisionExporter` 继续同时导出客户端与服务端关卡文件。客户端和服务端仍使用同一份碰撞数据。

## 3. 资源包与地址

### 3.1 Collector

在 YooAsset Collector 中创建以下规则：

| 项 | 值 |
| --- | --- |
| 资源包 | `GameAssets` |
| 收集目录 | `Assets/GameAssets` |
| 分包方式 | 按目录分包 |
| 寻址方式 | 直接加载的资源使用显式地址 |
| 标签 | 第一版不按标签拆分下载 |

首版自动下载 `GameAssets` 的全部更新。资源规模增加后，再按标签创建下载器。

### 3.2 显式地址

业务代码只直接加载以下入口资源：

| 地址 | 资源 |
| --- | --- |
| `catalog/hero` | `HeroCatalog.asset` |
| `catalog/enemy` | `EnemyCatalog.asset` |
| `weapon/weapon_01` | `weapon_01_prefab.prefab` |
| `animation/player` | `Player.controller` |
| `animation/enemy_01` | `enemy_01.controller` |
| `ui/crosshair` | `crosshair-022.png` |
| `vfx/shot_effect` | `ShotEffect.prefab` |
| `material/capsule_base` | `CapsuleBase.mat` |

角色预制体、敌人预制体、模型、贴图、Avatar 和动画片段由资源依赖关系加载，不设置业务加载地址。

### 3.3 旧分包标记

YooAsset Collector 接管分包后，清除以下手工 `assetBundleName`：

- `heros`
- `enemys`
- `weapons`
- `player_anim`
- `weapon_vfx`

项目不再依赖 `.meta` 中的 `assetBundleName` 管理业务资源。

## 4. 运行时结构

### 4.1 模块职责

新增客户端资源模块，放在 `Client/Assets/Scripts/Fantasy/Content`。

`ClientResourceService` 管理应用级 YooAsset 生命周期：

- 初始化 `YooAssets`。
- 创建并初始化 `GameAssets` 资源包。
- 根据 Windows 或 Android 平台创建远端服务。
- 请求资源版本、加载资源清单并创建下载器。
- 向启动界面报告版本检查、下载大小和下载进度。

`WorldAssetSet` 管理单局资源：

- 保存 `HeroCatalog`、`EnemyCatalog`、武器预制体、动画控制器、准星、特效模板和基础材质。
- 保存上述资源对应的 YooAsset `AssetHandle`。
- 提供 `LoadAsync` 和 `Dispose`。
- 在全部场景对象销毁后释放句柄。

`FantasyBootstrap` 持有 `ClientResourceService` 和当前 `WorldAssetSet`：

- 启动时先完成资源系统初始化和更新检查。
- 资源准备完成后显示登录界面。
- 登录成功后异步加载 `WorldAssetSet`，再创建预测、视图、特效和 HUD。
- 断线时先销毁场景对象，再释放 `WorldAssetSet`。
- 重连时重新创建 `WorldAssetSet`，复用已经下载的资源包。

### 4.2 启动流程

启动流程固定如下：

1. 读取内置启动配置。
2. 初始化 `YooAssets` 并创建 `GameAssets`。
3. 请求远端资源版本。
4. 加载对应资源清单。
5. 创建资源下载器。
6. 无更新时进入登录界面。
7. 有更新时显示下载大小和进度，下载完成后进入登录界面。
8. 远端检查失败时显示错误和重试入口。资源检查成功前不进入登录界面。

资源下载失败不能破坏当前可用的内置资源。应用退出后重新下载时，YooAsset 负责校验和修复缓存文件。

### 4.3 登录与清理流程

登录成功后执行以下步骤：

1. 调用 `WorldAssetSet.LoadAsync`。
2. 从 `WorldAssetSet` 读取已经加载的资源。
3. 创建本地角色、远端视图、`ShotEffects` 和 `HitMarkerUI`。
4. 把 `ShotEffect` 模板传给 `ShotEffects`。
5. 把准星精灵传给 `HitMarkerUI`。
6. 把 `CapsuleBase` 模板传给创建运行时材质的方法。

清理世界时按相反顺序执行：

1. 销毁角色、敌人、特效和临时材质。
2. 清空 `EntityViewManager`。
3. 释放本地角色和远端角色实例。
4. 调用 `WorldAssetSet.Dispose` 释放资源句柄。
5. 清空 `FantasyBootstrap` 中的资源引用。

`WorldAssetSet.Dispose` 必须在所有使用这些资源的对象销毁后执行。

### 4.4 异步边界

`FantasyBootstrap.InitializeWorld` 改为异步流程。账号登录、断线重连和资源加载仍由 `FantasyBootstrap` 的状态机管理。

异步加载恢复后，检查当前界面状态和对象仍然有效，再继续创建表现对象。连接在加载期间断开时，不创建新的表现对象。

## 5. YooAsset 运行模式

### 5.1 编辑器

Unity 编辑器使用 `EditorSimulateMode`。

开发人员在编辑器中修改表现资源后直接进入 `FantasyMain`。编辑器不需要先运行资源构建命令。

### 5.2 Windows 与 Android 包

Windows 和 Android 包统一使用 `HostPlayMode`。

HostPlayMode 同时配置：

- 安装包内置资源。
- 应用沙盒缓存。
- 默认远端地址。
- 备用远端地址。

Windows 测试包连接本地或测试资源服务器。Android 正式包使用 HTTPS 资源服务器。

Windows 测试包与 Android 包运行同一套更新流程。项目不增加另一套离线资源模式。

## 6. 平台目录与版本

### 6.1 远端目录

资源服务器按平台和客户端兼容版本划分目录：

```text
resources/
    Windows64/
        dev/
    Android/
        0.1/
```

远端地址只包含平台和客户端兼容版本。YooAsset 的版本文件决定当前最新资源版本，不在基础地址中写死最新资源版本。

同一轮发布的 Windows 和 Android 资源使用同一个业务资源版本号，例如 `0.1.0-r1`。平台 AssetBundle 分别构建，逻辑版本保持一致。

### 6.2 脚本兼容

资源热更新不改变客户端脚本。资源预制体只能引用当前客户端已有的组件和序列化字段。

新增脚本、修改组件契约或删除序列化字段时，需要发布新的客户端兼容版本。客户端资源目录或 YooAsset 更新流程必须隔离不兼容的脚本版本。

## 7. 构建流程

### 7.1 依赖

在 `Client/Packages/manifest.json` 中固定 YooAsset 版本：

```json
"com.tuyoogame.yooasset": "https://github.com/tuyoogame/YooAsset.git?path=/Assets/YooAsset#3.0.7"
```

不在 `manifest.json` 中跟踪 `main` 分支。

### 7.2 资源构建

新增 `GameResourceBuild` 编辑器工具，输入为 `BuildTarget`、资源版本和输出目录。

一次资源构建产生两组文件：

- 内置资源目录。客户端出包前复制到 `Client/Assets/StreamingAssets/yoo`。
- 远端发布目录。用于发布到资源服务器。

`Client/Assets/StreamingAssets/yoo` 是生成目录，不提交 Git。

### 7.3 Windows 出包

Windows 客户端构建按以下顺序执行：

1. 使用 `BuildTarget.StandaloneWindows64` 构建 `GameAssets`。
2. 把内置资源复制到 `Client/Assets/StreamingAssets/yoo`。
3. 调用 Unity 构建 Windows 客户端。
4. 把远端发布目录写入 `Build/ResourceCDN/Windows64/dev`。

最终客户端输出继续使用 `Client/Build/WindowsClient`。

### 7.4 Android 出包

Android 客户端构建按以下顺序执行：

1. 使用 `BuildTarget.Android` 构建 `GameAssets`。
2. 把内置资源复制到 `Client/Assets/StreamingAssets/yoo`。
3. 调用 Unity 构建 Android APK 或 AAB。
4. 把远端发布目录写入 `Build/ResourceCDN/Android/0.1`。
5. 目录中的 `0.1` 与客户端兼容版本一致。

Android 开发验证使用 APK。商店发布使用 AAB 时，继续使用同一套 YooAsset 资源包。

### 7.5 出包面板

`Tools > Multiplayer-TPS` 出包面板增加以下入口：

- 仅构建资源。
- 打包 Windows 测试客户端。
- 打包 Android 客户端。

Windows 和 Android 客户端出包都先构建对应平台资源，再构建 Player。开发人员不手工分别执行两套出包步骤。

## 8. 旧链路清理

接入提交必须一次完成以下切换，不保留旧链路兼容代码。

删除以下文件及其 `.meta`：

- `Client/Assets/Editor/Build/BuildAssetBundles.cs`
- `Client/Assets/Scripts/Shared/Assets/AssetBundleManager.cs`
- `Client/Assets/Scripts/Shared/Assets/SingletonAutoMono.cs`
- `Client/Assets/Scripts/Client/Resources/Demo/BundleDownloader.cs`
- `Client/Assets/Scenes/ResTestDemo.unity`
- `Client/Assets/Scripts/Fantasy/Presentation/CharacterAssetLoader.cs`

删除空目录及对应 `.meta`：

- `Client/Assets/Scripts/Client`
- `Client/Assets/Scripts/Shared/Assets`
- `Client/Assets/StreamingAssets/PC`

更新以下脚本：

- `FantasyBootstrap` 使用 `ClientResourceService` 和 `WorldAssetSet`。
- `ShotEffects` 接收特效模板。
- `HitMarkerUI` 接收准星精灵。
- `RemotePlayerView` 接收基础材质模板。
- `LevelCollisionExporter` 把客户端关卡文件写入 `Resources/Levels`。
- `FPSGameBuild` 和出包面板同时支持 Windows 与 Android。

完成资源加载链路切换后，全仓库不得再出现旧的 `AssetBundle.LoadFromFile`、`AssetBundleManager`、`BundleDownloader` 或 `StreamingAssets/PC` 引用。

## 9. 工具与忽略规则

`Tools/StartLocalHttpServer.bat` 改为启动 `Build/ResourceCDN`。

`.gitignore` 做以下调整：

- 删除 `Client/Assets/StreamingAssets/PC` 忽略项。
- 增加 `Client/Assets/StreamingAssets/yoo` 忽略项。
- 继续忽略 `Client/Build` 和 `Build`。

YooAsset Collector 配置、运行时配置和资源源码进入 Git。AssetBundle、远端发布目录和应用内置资源副本不进入 Git。

## 10. 文档维护

接入实施时同步更新以下文档：

- `docs/architecture-overview.md`：替换客户端资源加载说明和目录职责。
- `docs/Skills/build-and-release.md`：增加 Windows 与 Android 的资源构建、出包和远端发布步骤。
- `docs/agent/current-phase-constraints.md`：记录客户端目标从 Windows 单平台扩展为 Windows 与 Android。
- `AGENTS.md`：把旧 AssetBundle 管理约定改为 YooAsset 接入文档入口。
- 删除 `docs/asset-bundle-manager.md`，避免保留失效规则。

## 11. 接入完成检查

接入完成后检查以下项目：

- Unity 编译无错误。
- `FantasyMain` 正常启动，日志没有资源系统异常。
- 编辑器使用 `EditorSimulateMode` 加载表现资源。
- Windows 和 Android 出包前都先生成对应平台的 `GameAssets`。
- 客户端只通过 `ClientResourceService` 和 `WorldAssetSet` 加载表现资源。
- 对局清理顺序为先销毁对象，再释放资源句柄。
- 仓库不再包含旧 AssetBundle 工具、下载演示和 `StreamingAssets/PC`。
- Android 包不通过普通文件路径读取 APK 内资源。

功能验收、资源下载检查、Android 真机检查和多人验收在用户明确要求后单独执行。接入阶段只执行编译、正常入口启动和日志检查。
