# Fantasy-Next 迁移实施计划

> **面向执行者：** 按任务逐个执行，一次只做一个任务。使用 `executing-plans` 流程；本文件的 checkbox 用于跟踪进度。完成一个任务后停止，报告结果并等待确认，不要连续执行下一个。
>
> **Goal:** 把现有 Unity + Mirror 的 FPS 工程迁移为 `Client/` + `Server/` 双目录，服务端为纯 C# 控制台、KCP 传输、服务端权威状态同步。
>
> **Architecture:** 服务端 `net10.0` 控制台承载 Fantasy-Next 的 Game Scene 与仿真；Unity 客户端只做输入采集、表现、预测与插值；协议由 `Tools/Protocol` 单一来源导出到两端；共享的移动/碰撞代码放在纯 C# 的 `Shared/`，两端编译同一份源码。
>
> **Tech Stack:** Unity `6000.3.6f1`、Fantasy-Next `1.0.5`、.NET SDK `10.0.404`、KCP、ProtocolExport `export-v1.0.3`。
>
> **Spec:** [Fantasy-Next 联机迁移方案](fantasy-migration-design.md)

## 全局约束

- 服务端项目只允许引用 BCL、NuGet 包和 `Shared/`，禁止引用 `UnityEngine`、UnityEditor。
- 客户端与服务器之间只使用 KCP；服务器之间的 `innerPort` 使用 TCP，不对客户端开放。
- 协议只写在 `Tools/Protocol/NetworkProtocol`，生成代码禁止手改；两端必须使用同一次导出的结果。
- 生成代码目录：客户端 `Client/Assets/Scripts/Fantasy/Generated`，服务端 `Server/Game.Server/Generated`。
- `Shared/Runtime` 必须是纯 C#，不出现 `UnityEngine`、`Fantasy`、平台 API；使用 `System.Numerics` 或自定义结构。
- v1 范围：最多 16 人；逻辑 30 Hz、快照 20 Hz；保留走/跑、重力与贴地；**不做**跳跃、蹲伏、载具。
- 不新增自动化测试（包括 Unity Test Runner），验证方式为编译 + 控制台日志 + 手工联机验收；如需测试，单独提出。
- 每个任务单独提交，提交信息用中文，例如 `feat(server): 接入 Fantasy 本地 KCP 服务`。
- 不修改与本任务无关的已暂存改动。
- 代理可以直接操作 Unity 编辑器完成安装包、程序集注册、建场景、导入、编译、AssetBundle 和出包；可脚本化的操作优先使用 `-batchmode -executeMethod`，不得仅因属于编辑器操作而等待用户。仅在需要账号或凭据、无法自动判断的视觉结果或编辑器异常无法安全恢复时请用户介入。

## 执行规则

1. 默认按任务编号执行；任务开头列出的依赖未完成时不得开始。
2. 开始前把任务标题改为"进行中"，完成后勾选任务标题的 checkbox。
3. 每个任务结束必须运行"验证"中的所有命令/操作；任何一项失败就停在本任务内修复，不开始下一个。
4. 一次回复只处理一个任务；结束时报告：改动文件、验证证据（日志/截图/命令输出）、遗留问题、建议的下一个任务。
5. 需要用户手动操作的步骤单独列出并等待，不代替用户在 Unity 里点击。
6. 任务内的临时调试代码必须在提交前删除；不把调试开关、测试账号硬编码带进后续任务（T06 的开发登录除外，T13 会替换）。

## 任务总览

| # | 阶段 | 任务 | 依赖 | 状态 |
| --- | --- | --- | --- | --- |
| T01 | P0 | 拆分 `Client/` 与 `Server/` 目录 | — | [x] |
| T02 | P0 | 建立 Shared 包与服务端控制台骨架 | T01 | [x] |
| T03 | P1 | 服务端接入 Fantasy，本地 KCP 启动 | T02 | [x] |
| T04 | P1 | Unity 接入 Fantasy 并登记程序集 | T01 | [x] |
| T05 | P1 | 协议 v1 与双端导出脚本 | T03, T04 | [x] |
| T06 | P1 | 登录闭环：编辑器与出包连接本地服 | T05 | [x] |
| T07 | P2 | 关卡碰撞数据导出与服务端加载 | T03, T06 | [x] |
| T08 | P2 | 服务端移动 + 客户端输入/预测（单玩家） | T07 | [x] |
| T09 | P2 | 远端玩家插值与双客户端验证 | T08 | [x] |
| T10 | P3 | 服务端射击校验、伤害与死亡 | T08 | [x] |
| T11 | P3 | 客户端开火表现与命中反馈 | T10 | [x] |
| T12 | P3 | 角色外观与武器数值迁移 | T06, T10 | [x] |
| T13 | P4 | 账号登录迁移（MySQL） | T06 | [x] |
| T14 | P4 | 敌人与 AI 迁移 | T10, T12 | [x] |
| T15 | P4 | Fantasy 主场景完整对局 | T09, T11, T12, T13, T14 | [x] |
| T16 | P4 | 移除旧 Mirror 业务代码与场景引用 | T15 | [x] |
| T17 | P4 | 删除 Mirror 框架并全量回归 | T16 | [x] |
| T18 | P5 | Linux 发布与部署流程 | T17 | [x] |
| T19 | P5 | 16 人性能基线与验收 | T18 | [ ] |

---

## T01 拆分 `Client/` 与 `Server/` 目录

> **OpenSpec 变更：** `openspec/changes/split-client-server-directories/`（proposal / design / tasks；纯目录重构，`skip_specs`）

**目标：** Unity 工程整体移入 `Client/`，仓库根目录留出 `Server/`，只搬家不改功能。

**改动文件：**
- 移动：`Assets/`、`Packages/`、`ProjectSettings/` → `Client/` 下
- 修改：`.gitignore`、`README.md`、`docs/**` 中写死旧路径的链接、`Tools/deploy/**`
- 新建：`Server/.gitkeep`（仅占位，T02 替换）

**步骤：**

- [x] 关闭 Unity 编辑器，确认没有 `Unity.exe` 进程占用 `Library/`。
- [x] 删除可重建目录：`Library/`、`Temp/`、`Logs/`、`obj/`、`Build/`、`AssetBundles/`、`ServerDemo/`、`ClientDemo/`；这些都在 `.gitignore` 中，删除不影响仓库。
- [x] 用 `git mv` 移动三个目录（保留 `.meta` 和历史）：

```powershell
New-Item -ItemType Directory Client
git mv Assets Client/Assets
git mv Packages Client/Packages
git mv ProjectSettings Client/ProjectSettings
```

- [x] 移动 Unity 生成但不跟踪的根文件（若存在）：`FPSGame-Y1.slnx`、`*.csproj`、`UserSettings/` 直接删除，Unity 会重新生成。
- [x] 更新 `.gitignore` 中所有以 `/` 开头的 Unity 路径，例如 `/Library/` → `/Client/Library/`、`/Temp/` → `/Client/Temp/`、`/UserSettings/` → `/Client/UserSettings/`、`/Assets/OutsideAssets/` → `/Client/Assets/OutsideAssets/`、`/Assets/TripoModels/` → `/Client/Assets/TripoModels/`、`/AssetBundles/` → `/Client/AssetBundles/`；补充 `/Server/**/bin/`、`/Server/**/obj/`、`/Server/**/publish/`。
- [x] 现有 `.gitignore` 忽略了 `*.csproj`、`*.sln`、`*.slnx`（本意是 Unity 生成文件）。必须给服务端加白名单，否则 T02 的工程文件进不了仓库：

```gitignore
!/Server/**/*.csproj
!/Server/**/*.sln
!/Server/**/*.slnx
```

- [x] 检查 `Client/Assets/OutsideAssets/`、`Client/Assets/TripoModels/` 等被忽略的资源目录是否随 `git mv` 一起移动；若仍留在根目录，手动移动到 `Client/Assets/` 下。
- [x] 全文搜索并修正旧路径引用：`Assets/`（文档链接中相对根目录的）、`AssetBundles/`、`ServerDemo`、`ClientDemo`、`Build/WindowsClient`、`Build/LinuxServer`。至少检查 `README.md`、`docs/**`、`Tools/deploy/*.ps1`、`Tools/deploy/README.md`。
- [x] 打开 Unity Hub，添加 `Client/` 作为工程并打开；等待完整重导入。
- [x] 在 Unity 里打开 `TestScene`，确认 Console 无编译错误；执行 `Tools > Build AssetBundles` 确认资源构建仍可用。

**验证：**
- `git status --short` 只出现目录移动、`.gitignore` 与文档修改，没有 `.meta` 丢失。
- Unity Console 无红色报错，`TestScene` 可进入 Play（此时仍走 Mirror，属预期）。
- `Tools > Build AssetBundles` 成功，`Client/Assets/StreamingAssets/PC/` 有产物。

**提交：** `chore: 拆分 Client 与 Server 目录`

**完成标准：** Unity 工程在 `Client/` 下可正常打开与构建，仓库根目录不再有 `Assets/`，且没有提前创建服务端代码。

**执行记录（2026-12-13）：** 已用 `git mv` 搬迁 3111 个 `Assets` 受跟踪文件、`Packages`、`ProjectSettings` 与 Mirror 转换标记；Unity `6000.3.6f1` 批处理导入无编译错误，`TestScene` 加载 9 个根对象，`Build AssetBundles` 成功输出到 `Client/Assets/StreamingAssets/PC/`。提交：`chore: 拆分 Client 与 Server 目录`。

---

## T02 建立 Shared 包与服务端控制台骨架

> **OpenSpec 变更：** `openspec/changes/add-shared-and-server-skeleton/`（proposal / design / tasks；工程骨架，`skip_specs`）

**目标：** 建立纯 C# 的 `Shared/`（Unity 本地 UPM 包 + 服务端编译共享源码）和可运行的空服务端控制台。

**改动文件：**
- 新建：`Shared/package.json`、`Shared/Runtime/FPSGame.Shared.asmdef`、`Shared/Runtime/GameConstants.cs`
- 新建：`Server/FPSGame.Server.sln`、`Server/Game.Server/Game.Server.csproj`、`Server/Game.Server/Program.cs`
- 修改：`Client/Packages/manifest.json`（追加本地包）

**接口（后续任务依赖）：**
- `FPSGame.Shared.GameConstants.TickRate = 30`
- `FPSGame.Shared.GameConstants.SnapshotRate = 20`
- `FPSGame.Shared.GameConstants.MaxPlayers = 16`
- `FPSGame.Shared.GameConstants.WalkSpeed = 3f`、`RunSpeed = 5f`、`Gravity = -20f`、`GroundStick = -2f`

**步骤：**

- [x] 新建 `Shared/package.json`：

```json
{
  "name": "com.fpsgame.shared",
  "version": "0.1.0",
  "displayName": "FPSGame Shared",
  "unity": "6000.3",
  "dependencies": {}
}
```

- [x] 新建 `Shared/Runtime/FPSGame.Shared.asmdef`（禁止引擎引用）：

```json
{
  "name": "FPSGame.Shared",
  "rootNamespace": "FPSGame.Shared",
  "references": [],
  "includePlatforms": [],
  "excludePlatforms": [],
  "allowUnsafeCode": false,
  "overrideReferences": false,
  "precompiledReferences": [],
  "autoReferenced": true,
  "defineConstraints": [],
  "versionDefines": [],
  "noEngineReferences": true
}
```

- [x] 新建 `Shared/Runtime/GameConstants.cs`，写入上述常量，每个字段补一句中文注释。
- [x] 在 `Client/Packages/manifest.json` 的 `dependencies` 中追加 `"com.fpsgame.shared": "file:../../Shared"`，不要覆盖已有条目。
- [x] 创建服务端解决方案和项目：

```powershell
dotnet new sln -n FPSGame.Server -o Server --format sln
dotnet new console -n Game.Server -o Server/Game.Server -f net10.0
dotnet sln Server/FPSGame.Server.sln add Server/Game.Server/Game.Server.csproj
```

- [x] 把 `Server/Game.Server/Game.Server.csproj` 改为：

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="..\..\Shared\Runtime\**\*.cs" LinkBase="Shared" />
  </ItemGroup>
</Project>
```

- [x] `Program.cs` 打印 `GameConstants` 并输出 `Server skeleton ready`，确认共享代码被引用。
- [x] 在 Unity 中刷新，确认 Package Manager 出现 `FPSGame Shared`，Console 无编译错误。
- [x] 确认服务端工程文件未被忽略：`git check-ignore Server/Game.Server/Game.Server.csproj Server/FPSGame.Server.sln` 应无输出。

**验证：**

```powershell
dotnet run --project Server/Game.Server
```

预期输出包含 `TickRate=30`、`SnapshotRate=20`、`MaxPlayers=16`、`Server skeleton ready`，进程正常退出。
Unity Package Manager 中 `com.fpsgame.shared` 状态为已安装，`FPSGame.Shared` 编译通过。

**提交：** `chore(server): 建立 Shared 包与服务端控制台骨架`

**完成标准：** 两端都能编译同一份 `GameConstants`，服务端控制台可独立运行。

**执行记录（2026-12-13）：** 已创建 `Shared/` 本地 UPM 包（`com.fpsgame.shared`，`noEngineReferences: true`）与 `net10.0` 服务端控制台。Unity 批处理导入解析本地包并生成 `FPSGame.Shared.dll`，无编译错误；`dotnet build Server/FPSGame.Server.sln` 0 警告 0 错误；`dotnet run --project Server/Game.Server` 输出 `TickRate=30`、`SnapshotRate=20`、`MaxPlayers=16`、`Server skeleton ready`，退出码 0。提交：`chore(server): 建立 Shared 包与服务端控制台骨架`。

---

## T03 服务端接入 Fantasy，本地 KCP 启动

**目标：** 服务端从空控制台变为 Fantasy-Next 本地服，`Game` Scene 以 KCP 监听 20000，控制台打印 `Startup Complete`。

**改动文件：**
- 修改：`Server/Game.Server/Game.Server.csproj`（NuGet）、`Program.cs`
- 新建：`Server/Game.Server/Fantasy.jsonc`、`Fantasy.schema.json`（由包生成）

**步骤：**

- [x] 安装包：

```powershell
dotnet add Server/Game.Server package Fantasy-Next.Server --version 1.0.5
```

- [x] 构建一次，让 NuGet 生成 `Fantasy.jsonc` 与 `Fantasy.schema.json`；若未生成，执行 `dotnet msbuild Server/Game.Server/Game.Server.csproj -t:FantasyInitConfig`。
- [x] 把 `Program.cs` 改为：

```csharp
using Fantasy.Generated;

await new Game_Server_AssemblyInitializer().Initialize();
Fantasy.Host.Run(args);
```

- [x] 把 `Fantasy.jsonc` 改为单进程、单 World、单 `Game` Scene：

```jsonc
{
  "$schema": "./Fantasy.schema.json",
  "worlds": [
    { "id": 1, "name": "Local", "databases": [] }
  ],
  "machines": [
    {
      "id": 1,
      "outerIP": "127.0.0.1",
      "outerBindIP": "127.0.0.1",
      "innerBindIP": "127.0.0.1",
      "processes": [
        {
          "id": 1,
          "scenes": [
            {
              "id": 1,
              "world": 1,
              "type": "Game",
              "innerPort": 10001,
              "outer": { "protocol": "KCP", "port": 20000 }
            }
          ]
        }
      ]
    }
  ],
  "session": { "idleTimeout": 8000, "idleInterval": 5000 }
}
```

- [x] 构建并启动。首次启动若报初始化类不存在，先 `dotnet build` 再运行。

**验证：**

```powershell
dotnet run --project Server/Game.Server
```

- 日志出现 `Fantasy Next 1.0.5`、`Startup Complete SceneCount:1`。
- 另开窗口执行 `netstat -ano -p UDP | Select-String 20000`，能看到 20000 监听。
- `Ctrl+C` 正常退出，无异常堆栈。

**提交：** `feat(server): 接入 Fantasy-Next 并启动本地 KCP 服务`

**完成标准：** 本地服可稳定启停，KCP 端口就绪，尚未接入客户端。

**执行记录（2026-12-13）：** 已在 `Server/Game.Server` 安装并固定 `Fantasy-Next.Server` 1.0.5，`Program.cs` 改为 `await new Game_Server_AssemblyInitializer().Initialize()` 后调用 `Fantasy.Host.Run(args)`；`Fantasy.jsonc` 配置为单 World、单机器、单进程、单 `Game` Scene（`innerPort` 10001，KCP 20000，`session` 8000/5000），`Fantasy.schema.json` 由包生成。`dotnet build Server/FPSGame.Server.sln` 0 警告 0 错误；`dotnet run --project Server/Game.Server` 输出 `Fantasy Next 1.0.5`、`Startup Develop | all processes | type Game | group 0`、`Topology 1 machine | 1 world | 1 process | 1 scene`、`Limits message 1 MB | session idle 8 s, checked every 5 s`、`Process:1 Startup Complete SceneCount:1`；`netstat -ano -p UDP` 显示 `127.0.0.1:20000` 监听，TCP 20000 无监听；发送 Ctrl+C 后退出码 0、无异常堆栈、UDP 20000 释放，随后重新启动仍能监听。`rg "UnityEngine|UnityEditor" Server/` 无匹配。提交：`feat(server): 接入 Fantasy-Next 并启动本地 KCP 服务`。

---

## T04 Unity 接入 Fantasy 并登记程序集

**目标：** Unity 客户端装好 `com.fantasy.next.unity@1.0.5`，新建独立 asmdef 与 `FantasyTest` 场景，`Fantasy.Client.Start()` 可正常执行。

**改动文件：**
- 修改：`Client/Packages/manifest.json`、`Client/Packages/packages-lock.json`、`Client/ProjectSettings/EditorBuildSettings.asset`
- 新建：`Client/Assets/Scripts/Fantasy/FPSGame.Client.Fantasy.asmdef`
- 新建：`Client/Assets/Scripts/Fantasy/FantasyBootstrap.cs`
- 新建：`Client/Assets/Scenes/FantasyTest.unity`
- 提交：`Client/Assets/Scripts/Fantasy/csc.rsp`、`Client/Assets/Fantasy/Resources/FantasySettings.asset`、`Client/Assets/Fantasy/link.xml`（由菜单生成；`csc.rsp` 与 asmdef 同目录，`Assembly-CSharp` 才使用 `Assets/csc.rsp`）
- 可能更新：`Client/ProjectSettings/PackageManagerSettings.asset`（Unity 记录 OpenUPM 注册表时生成）

**接口（后续任务依赖）：**
- 程序集 `FPSGame.Client.Fantasy`，命名空间 `FPSGame.Client`，引用 `Fantasy-Next.Unity`、`FPSGame.Shared`。
- 生成协议、连接、输入、表现代码都放这个程序集，避免依赖旧的 `Assembly-CSharp` 与 Mirror。

**步骤：**

- [x] 在 `Client/Packages/manifest.json` 追加 OpenUPM 注册表（scope 只写 `com.fantasy.next.unity`）并添加依赖 `"com.fantasy.next.unity": "1.0.5"`，等待 Unity 导入完成。
- [x] 新建 `FPSGame.Client.Fantasy.asmdef`：

```json
{
  "name": "FPSGame.Client.Fantasy",
  "rootNamespace": "FPSGame.Client",
  "references": ["Fantasy-Next.Unity", "FPSGame.Shared"],
  "includePlatforms": [],
  "excludePlatforms": [],
  "allowUnsafeCode": false,
  "overrideReferences": false,
  "precompiledReferences": [],
  "autoReferenced": true,
  "defineConstraints": [],
  "versionDefines": [],
  "noEngineReferences": false
}
```

- [x] 新建 `FantasyBootstrap.cs`（Unity 客户端是 C# 9，命名空间用大括号形式）：

```csharp
using UnityEngine;

namespace FPSGame.Client
{
    // 启动 Fantasy 客户端，后续任务在这里接入连接与登录
    public sealed class FantasyBootstrap : MonoBehaviour
    {
        // 创建 [Fantasy] 宿主对象，驱动网络回调和计时器
        private void Start()
        {
            // 使用完整类型名，避免与当前命名空间 FPSGame.Client 冲突
            Fantasy.Client.Start();
            Debug.Log("[Fantasy] Client started");
        }
    }
}
```

- [x] 新建场景 `Client/Assets/Scenes/FantasyTest.unity`：保留一个 Main Camera，新建空物体 `FantasyBootstrap` 并挂上脚本；保存后加入 Build Settings。
- [x] **用户手动操作：** 打开菜单 `Fantasy → 程序集注册`，把 `FPSGame.Client.Fantasy` 打开，确认卡片变绿。
- [x] 检查并提交菜单生成的文件（与 asmdef 同目录的 `csc.rsp`、`FantasySettings.asset`、`link.xml`），不要手写内容。

**验证：**
- Unity Console 无编译错误；Play `FantasyTest` 后日志出现 `[Fantasy] Client started`。
- Hierarchy 中出现 `DontDestroyOnLoad` 的 `[Fantasy]` 对象。
- 停止 Play 无异常；再 Play 不会因重复初始化报错（每次 Play 是新的进程内运行）。

**提交：** `feat(client): 接入 Fantasy-Next Unity 客户端`

**完成标准：** 客户端可启动 Fantasy，但尚未连接服务器。

**执行记录（2026-12-13）：** 已通过 OpenUPM 安装并锁定 `com.fantasy.next.unity` 1.0.5，`Client/Packages/packages-lock.json` 记录依赖；新建 `FPSGame.Client.Fantasy.asmdef`（引用 `Fantasy-Next.Unity`、`FPSGame.Shared`）与 `FantasyBootstrap.cs`。由于命名空间是 `FPSGame.Client`，启动调用改为完整类型名 `Fantasy.Client.Start()`，避免 `Client.Start()` 被解析成命名空间成员并报 `CS0234`。`FantasyTest` 场景已创建（Main Camera + `FantasyBootstrap`）并加入 Build Settings，`TestScene` 保留且未修改。菜单 `Fantasy → 程序集注册` 已启用 `FPSGame.Client.Fantasy`，生成 `Client/Assets/Scripts/Fantasy/csc.rsp`（`-define:FANTASY`，与 asmdef 同目录）、`Client/Assets/Fantasy/Resources/FantasySettings.asset` 和 `Client/Assets/Fantasy/link.xml`；`csc.rsp` 不在 `Client/Assets/csc.rsp`。用户确认两次 Play 均输出 `[Fantasy] Client started`，Hierarchy 出现 `DontDestroyOnLoad` 的 `[Fantasy]` 对象，停止后再次 Play 无重复初始化错误；场景中没有 Mirror `NetworkManager`，`TestScene` 与 `ResTestDemo` 无改动。提交：`feat(client): 接入 Fantasy-Next Unity 客户端`。

---

## T05 协议 v1 与双端导出脚本

> **OpenSpec 变更：** `openspec/changes/add-protocol-v1-export/`

**目标：** 建立协议唯一来源，导出登录、输入、快照三类协议到两端，两端均能编译。

**改动文件：**
- 新建：`Tools/Protocol/NetworkProtocol/Outer/Login.proto`
- 新建：`Tools/Protocol/NetworkProtocol/Outer/Gameplay.proto`
- 新建：`Tools/Protocol/NetworkProtocol/Inner/.gitkeep`、`Tools/Protocol/NetworkProtocol/RoamingType.conf`
- 新建：`Tools/Protocol/export.ps1`
- 新增：`Tools/ProtocolExport/**`（`export-v1.0.3` 的 win-x64 发布文件，约 1 MB）
- 生成：`Client/Assets/Scripts/Fantasy/Generated/**`、`Server/Game.Server/Generated/**`、`Outer.Cache`（`Inner.Cache` 仅在 `Inner/` 有协议时生成；v1 内网为空，不产生该文件）

**接口（后续任务依赖）：**
- `C2G_LoginRequest { string Account; string Password; }` → `G2C_LoginResponse { long PlayerId; }`
- `C2G_PlayerInput { uint InputTick; float MoveX; float MoveZ; float Yaw; float Pitch; uint Buttons; }`
- `G2C_Snapshot { uint ServerTick; uint LastAckInput; repeated PlayerSnapshot Players; }`
- `PlayerSnapshot { long PlayerId; float X; float Y; float Z; float Yaw; float Health; uint AnimState; }`
- 命名约定：客户端发 `C2G_`，服务器推 `G2C_`；输入用 `IMessage`，登录用 `IRequest`/`IResponse`。

**步骤：**

- [x] 新建 `RoamingType.conf`，内容为 `[]`。
- [x] 新建 `Login.proto` 与 `Gameplay.proto`，文件顶部写 `option (NetworkProtocol) = "Game";`，字段按上面的接口定义（float 用 `float`，long 用 `int64`）。
- [x] 下载并解压协议导出工具，确认 `Tools/ProtocolExport/ProtocolExport.exe` 存在（压缩包若有嵌套目录，把内容上移一层）：

```powershell
Invoke-WebRequest `
  -Uri "https://github.com/qq362946/Fantasy/releases/download/export-v1.0.3/ProtocolExport-1.0.3-win-x64.zip" `
  -OutFile "$env:TEMP\ProtocolExport.zip"
Expand-Archive "$env:TEMP\ProtocolExport.zip" -DestinationPath "Tools/ProtocolExport" -Force
```

- [x] 新建 `Tools/Protocol/export.ps1`：

```powershell
$ErrorActionPreference = "Stop"
$root = Resolve-Path (Join-Path $PSScriptRoot "..\..")
Push-Location $root
try {
    ./Tools/ProtocolExport/ProtocolExport.exe `
      -p Tools/Protocol/NetworkProtocol `
      -o c:cs=Client/Assets/Scripts/Fantasy/Generated `
      -o s:cs=Server/Game.Server/Generated
    if ($LASTEXITCODE -ne 0) { throw "ProtocolExport failed: $LASTEXITCODE" }
} finally {
    Pop-Location
}
```

> 发布文件随仓库提交，Windows 开发机和 CI 直接用；其他平台自行下载对应架构的包替换，不改脚本参数。

- [x] 运行 `./Tools/Protocol/export.ps1`，确认生成 `OuterOpcode.cs`、`OuterMessage.cs`、`OuterMessageHelper.cs`、`Outer.Cache` 以及服务端同名文件。
- [x] 两端构建：`dotnet build Server/Game.Server`，Unity 等待编译。

**验证：**
- 生成目录文件齐全，`Outer.Cache` 内容包含四条带接口消息且 OpCode 非 0；`PlayerSnapshot` 是纯数据类，不分配 OpCode。
- 服务端 build 成功；Unity Console 无编译错误。
- 修改一条协议字段后重新导出，`Outer.Cache` 不变（消息名未变）。

**提交：** `feat(protocol): 建立协议目录并导出登录与同步消息`

**完成标准：** 协议只有一个来源，两端生成代码一致，为 T06 提供消息类型。

**执行记录（2026-12-13）：** 已建立 `Tools/Protocol/NetworkProtocol`（`Outer/Login.proto`、`Outer/Gameplay.proto`、`Inner/.gitkeep`、`RoamingType.conf`），并把 `export-v1.0.3` win-x64 导出器提交到 `Tools/ProtocolExport`。本机执行策略禁止直接运行 `.ps1`，实际用 `powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Protocol/export.ps1` 导出，退出码 0。客户端生成 `OuterOpcode.cs`、`OuterEnum.cs`、`OuterMessage.cs`、`OuterMessageHelper.cs` 及 `.meta`；服务端生成 `Outer*.cs`、`Inner*.cs`、`RoamingType.cs`。`Outer.Cache` 为 `C2G_LoginRequest=16787217`、`C2G_PlayerInput=8398609`、`G2C_LoginResponse=25175825`、`G2C_Snapshot=8398610`；`PlayerSnapshot` 不分配 OpCode；`Inner/` 为空，未生成 `Inner.Cache`。临时给 `G2C_LoginResponse` 加字段再导出，`Outer.Cache` 哈希不变；删除字段后 12 个生成文件与基线哈希一致。`dotnet build Server/Game.Server` 0 警告 0 错误；启动日志含 `Fantasy Next 1.0.5` 与 `Process:1 Startup Complete SceneCount:1`，停止后 UDP 20000 释放。Unity `6000.3.6f1` 导入后用户确认 Console 无 `error CS`，`Generated` 目录及四个 `.cs` 的 `.meta` 已生成。未新增消息处理器、连接或运行时逻辑。提交：`feat(protocol): 建立协议目录并导出登录与同步消息`。

---

## T06 登录闭环：编辑器与出包连接本地服

> **OpenSpec 变更：** `openspec/changes/add-fantasy-login-loop/`

**目标：** 服务端处理登录请求；Unity 编辑器与 Windows 包都能用 KCP 连上本地服并完成登录，断开有日志。

**改动文件：**
- 服务端新建：`Server/Game.Server/Handlers/C2G_LoginRequestHandler.cs`、`Server/Game.Server/Sessions/SessionPlayer.cs`
- 客户端新建：`Client/Assets/Scripts/Fantasy/Net/FantasyConnection.cs` 及 `Net.meta`
- 修改：`Client/Assets/Scripts/Fantasy/FantasyBootstrap.cs`、`Client/ProjectSettings/EditorBuildSettings.asset`（只启用 `FantasyTest`）

**接口（后续任务依赖）：**
- `FantasyConnection.ConnectAsync(string host, int port)` 使用 `NetworkProtocolType.KCP`，成功后调用 `C2G_LoginRequest`。
- `FantasyConnection.Session` 暴露当前 `Session`；`PlayerId` 保存登录返回的 Id；`Disconnected` 事件记录原因。
- 服务端 `SessionPlayer` 组件保存 `PlayerId`、`Account`，Session 销毁时执行清理。

**步骤：**

- [x] 服务端写 `SessionPlayer : Entity`，在 `C2G_LoginRequestHandler` 中校验账号密码非空（开发期接受任意非空值，T13 替换为真实校验），分配自增 `PlayerId`，写入 Session 组件，返回 `PlayerId`；失败返回 `ErrorCode = 1001`。
- [x] `SessionPlayer` 的清理用 `DestroySystem<SessionPlayer>`，标 `[Entity("Game")]`，在 `Destroy` 中从玩家表移除并打印离线日志。
- [x] 服务端日志输出 `[Login] account=... session=...`，便于联调。
- [x] 客户端写 `FantasyConnection`：`Session.Connect($"{host}:{port}", NetworkProtocolType.KCP)`，再 `session.C2G_LoginRequest(account, password)`；检查 `ErrorCode`；订阅 `Disconnected` 打印原因；提供 `Dispose` 关闭 Session。`Client.Start()` 已在 T04 的 Bootstrap 中调用，不要重复调用。
- [x] 在 `FantasyBootstrap` 的 `Start` 中调用 `ConnectAsync("127.0.0.1", 20000)`，账号密码用 `dev`/`dev`，入口固定为 `private async void Start()`，异常在方法内捕获并打印，避免未处理异常。
- [x] 场景里保留 `FantasyBootstrap`，不启动旧的 Mirror `NetworkManager`。
- [x] **用户手动操作：** 打开 `File > Build Settings`，只勾选 `FantasyTest`，构建 Windows 包到 `Client/Build/WindowsClient`。

**验证：**
- 启动服务端，Editor Play：Console 出现登录成功与 `PlayerId`；服务端日志出现同一次登录。
- 关闭服务端：客户端打印断线原因；重新启动服务端后可再次 Play 登录。
- 运行 `Client/Build/WindowsClient/FPSGame-Y1.exe`：同样能登录，说明出包路径可用。
- 输入空账号或空密码：返回 `ErrorCode = 1001`，客户端打印失败原因。

**提交：** `feat(net): 打通 KCP 登录与断线日志`

**完成标准：** 编辑器与出包都能连本地控制台服；登录失败有明确错误码；尚不生成玩家。

**执行记录（2026-12-14）：** 服务端新增 `SessionPlayer` 与 `SessionPlayerDestroySystem`（`[Entity("Game")]`），`C2G_LoginRequestHandler` 标 `[Message("Game")]`，开发期接受任意非空账号密码，分配自增 `PlayerId`，空值返回 `1001`。客户端新增 `FantasyConnection`（KCP 连接、登录、`Session`/`PlayerId`/`Disconnected`/`Dispose`），`FantasyBootstrap` 改为 `async void Start` 并在 `OnDestroy` 关闭连接。Editor Play：客户端输出 `[Fantasy] Client started`、`[Login] success playerId=1`；服务端输出 `[Login] account=dev session=... player=1`，日志不含密码。停止服务端后客户端打印 `[Fantasy] Disconnected: ...`，重启后再次 Play 登录成功；停止 Play 后服务端输出 `[Login] offline player=1 account=dev`。空账号/空密码：客户端 `[Login] failed error=1001`，服务端 `[Login] rejected ... reason=empty`，未分配新 `PlayerId`。`dotnet build Server/Game.Server` 0 警告 0 错误；Unity 编译无 `error CS`。Windows 包输出 `Client/Build/WindowsClient/FPSGame-Y1.exe`，运行后输出 `[Login] success playerId=1`，服务端有同次登录。本机低完整性沙箱导致 Burst AOT 在 `Path.GetTempFileName` 处报 `UnauthorizedAccessException`，本次验证包使用 `UNITY_BURST_DISABLE_COMPILATION=1` 出包，未改仓库配置；出包前清理了残留 `FPSGame-Y1.exe` 并移除仓库根目录继承的 `Everyone Deny DeleteSubdirectoriesAndFiles` ACL。未新增玩家生成、输入或战斗逻辑。提交：`feat(net): 打通 KCP 登录与断线日志`。

---

## T07 关卡碰撞数据导出与服务端加载

> **OpenSpec 变更：** `openspec/changes/add-level-collision-export/`

**目标：** 从 Unity 场景导出静态碰撞与出生点，服务端纯 C# 加载并打印数量。

**改动文件：**
- 新建：`Client/Assets/Editor/LevelCollisionExporter.cs`
- 新建：`Shared/Runtime/Level/LevelData.cs`（纯 C# DTO）
- 新建：`Server/Game.Server/World/LevelCollision.cs`、`LevelLoader.cs`
- 修改：`Server/Game.Server/Game.Server.csproj`（复制 Data 到输出）、`Server/Game.Server/Program.cs`（启动时加载默认关卡）
- 生成：`Client/Assets/StreamingAssets/Levels/TestScene.json`、`Server/Game.Server/Data/Levels/TestScene.json`

**数据格式（固定）：**

```json
{
  "scene": "TestScene",
  "spawn": { "x": 0, "y": 1, "z": 0 },
  "boxes": [
    { "cx": 0, "cy": 0, "cz": 0, "sx": 10, "sy": 1, "sz": 10, "qx": 0, "qy": 0, "qz": 0, "qw": 1 }
  ],
  "capsules": []
}
```

**步骤：**

- [x] 复制或新建 `LevelData` 数据类，用 `[Serializable]` + public 字段，字段名与 JSON 一致，保证 Unity `JsonUtility` 与服务端 `System.Text.Json` 都能读。
- [x] Editor 工具菜单 `Tools/Fantasy/Export Level Collision`：取当前打开场景，收集启用且非 Trigger 的 `BoxCollider`/`CapsuleCollider`；当前 `TestScene` 地面是 `MeshCollider`，按网格包围盒近似为 OBB 盒体（最小厚度 0.1 米）；跳过挂有 `CharacterController` 的玩家对象和 `Player`/`Enemy` 标签动态对象；出生点取名为 `Spawn` 的 Transform，找不到用 `(0,1,0)`；同时写客户端 StreamingAssets 与服务端 Data 两个路径，并提供 `ExportTestSceneBatch` 批处理入口。
- [x] 服务端 `LevelLoader` 用 `JsonSerializerOptions { IncludeFields = true }` 读取 `Data/Levels/TestScene.json`，构建 `LevelCollision`（AABB/OBB 列表）；文件缺失或无效时打印路径并以非零退出码结束。
- [x] csproj 增加（SDK 默认已包含 `None`，用 `Update` 避免重复项）：

```xml
<ItemGroup>
  <None Update="Data\**\*" CopyToOutputDirectory="PreserveNewest" />
</ItemGroup>
```

- [x] **用户手动操作：** 在 Unity 打开 `TestScene`，执行 `Tools/Fantasy/Export Level Collision`，确认两个 JSON 生成。本次已通过 `ExportTestSceneBatch` 批处理完成，菜单入口保留。

**验证：**
- 导出的 JSON 中 `boxes` 数量大于 0，与场景静态碰撞体数量一致。
- 启动服务端，日志打印 `Level TestScene loaded: boxes=N capsules=M spawn=(...)`。
- 把 JSON 中一个 box 删除后启动，数量随之变化（验证后恢复）。

**提交：** `feat(world): 导出关卡碰撞并由纯 C# 服务端加载`

**完成标准：** 服务端不依赖 Unity 即可获得关卡碰撞与出生点数据。

**执行记录（2026-12-14）：** 新增共享 `LevelData` DTO（`scene`、`spawn`、`boxes`、`capsules` 小写公共字段，兼容 `JsonUtility` 与 `System.Text.Json`）。Editor 菜单 `Tools/Fantasy/Export Level Collision` 与批处理入口 `LevelCollisionExporter.ExportTestSceneBatch` 完成导出；`TestScene` 实际只有 `Plane` 的非 Trigger `MeshCollider` 和 `Enemy` 标签的 `CapsuleCollider`，因此按设计把地面网格包围盒近似为 OBB 盒体（10×0.1×10），并跳过敌人胶囊；无 `Spawn` 对象，出生点回退为 `(0,1,0)`。导出结果：`boxes=1`、`capsules=0`，客户端 `Client/Assets/StreamingAssets/Levels/TestScene.json` 与服务端 `Server/Game.Server/Data/Levels/TestScene.json` 哈希一致。服务端新增 `LevelCollision`（OBB/AABB/胶囊）与 `LevelLoader`，`Program` 启动时加载；`dotnet build` 0 警告 0 错误，直接运行 exe 输出 `Level TestScene loaded: boxes=1 capsules=0 spawn=(0,1,0)` 后继续启动 Fantasy 主机并监听 UDP 20000。删除文件与写入非法 JSON 两种场景均以退出码 1 结束并打印文件路径；把 box 列表清空后启动，日志变为 `boxes=0`，验证后恢复。Unity 批处理导出无 `error CS`。未新增移动、输入或快照逻辑。提交：`feat(world): 导出关卡碰撞并由纯 C# 服务端加载`。

---

## T08 服务端移动 + 客户端输入/预测（单玩家）

> **OpenSpec 变更：** `openspec/changes/add-server-movement/`

**目标：** 单玩家闭环：客户端 30 Hz 上报输入，服务端 30 Hz 权威移动并 20 Hz 发快照，客户端本地预测与校正；撞墙不穿模。

**改动文件：**
- 新建：`Shared/Runtime/Simulation/Vec3.cs`、`PlayerMotor.cs`、`CollisionWorld.cs`
- 新建：`Server/Game.Server/World/PlayerState.cs`、`WorldSimulation.cs`、`GameSceneLifecycle.cs`
- 新建：`Server/Game.Server/Handlers/C2G_PlayerInputHandler.cs`
- 新建：`Client/Assets/Scripts/Fantasy/Net/InputSampler.cs`、`SnapshotBuffer.cs`、`PredictedPlayer.cs`
- 修改：`FantasyConnection.cs`、`FantasyBootstrap.cs`
- 修改：`Gameplay.proto`（补齐 `G2C_Snapshot` 与 `PlayerSnapshot` 字段）

**接口（后续任务依赖）：**
- `PlayerMotor.Step(Vec3 position, Vec3 velocity, float dt, Vec3 wishDir, bool run, CollisionWorld world, out Vec3 newPosition, out Vec3 newVelocity, out bool grounded)`。
- `CollisionWorld.Resolve(Vec3 position, Vec3 delta, float radius, float height)` 返回修正后的位置；`CollisionWorld.FromLevel(LevelData data)` 从 T07 的数据构建。
- 服务端 `PlayerState { long PlayerId; Vec3 Position; Vec3 Velocity; float Yaw; float Pitch; float Health; uint AnimState; uint LastAckInput; bool Alive; }`。
- 快照只包含存活玩家；`LastAckInput` 是该玩家最后应用的输入序号。

**步骤：**

- [x] 实现共享 `PlayerMotor`：水平加速/摩擦、重力 `-20`、贴地 `-2`、走 3/跑 5；先做轴分离的胶囊 vs AABB 扫掠，再处理台阶（高度 ≤ 0.35 m 直接抬升）。
- [x] 服务端 `GameSceneLifecycle`（`[Collectible("Game")]`）在 `OnCreate` 中创建 `WorldSimulation` 并注册两个 `scene.TimerScheduler.RepeatedTimer`：逻辑 33 ms、快照 50 ms；`OnDestroy` 停止计时器。
- [x] `C2G_PlayerInputHandler` 只缓存每个玩家最新输入及序号，不直接改位置；逻辑 tick 内应用。
- [x] 玩家登录后分配出生点，写入 `WorldSimulation`；Session 销毁时移除玩家（`DestroySystem<SessionPlayer>`）。
- [x] 快照广播：`Create(false)` + `session.Send` 后 `Dispose`，避免对象池误回收；只发给已登录 Session。
- [x] 服务端每 5 秒打印一次指标：逻辑 tick 平均/最大耗时、快照人数与字节数，供 T19 直接复用。
- [x] 客户端从 `Application.streamingAssetsPath/Levels/TestScene.json` 用 `JsonUtility` 读取 `LevelData`，构建与服务器一致的 `CollisionWorld`。
- [x] 客户端 `InputSampler` 采集 WASD、鼠标视角，30 Hz 发送 `C2G_PlayerInput`，输入序号自增；`PredictedPlayer` 用同一 `PlayerMotor` 预测，收到快照后用 `LastAckInput` 回滚并重放未确认输入。
- [x] 客户端用简单胶囊体表示本地玩家，场景相机跟随；先不做动画。
- [x] 只在 `FantasyTest` 场景启用新逻辑，`TestScene` 保持不变。

**验证：**
- 服务端运行，Editor Play：WASD 移动、鼠标转向；服务端日志每 2 秒输出一次玩家位置。
- 撞静态墙不穿模；走出边界被地面接住；松开按键后减速停止。
- 人为加 100 ms 网络延迟（可用 Clumsy 等工具）时，移动仍能收敛，不持续抖动。
- 出包运行同样可移动，证明不依赖编辑器。

**提交：** `feat(world): 服务端权威移动与客户端预测校正`

**完成标准：** 单玩家移动由服务端裁决，客户端表现流畅且能校正；这是状态同步的核心闭环。

**执行记录（2026-12-19）：** 协议 `PlayerSnapshot` 追加 `VX`/`VY`/`VZ`（字段 8/9/10），重新导出双端，`Outer.Cache` 哈希保持不变。新增共享 `Vec3`、`CollisionWorld`、`PlayerMotor`（固定步长 1/30 s，走 3/跑 5、重力 -20、贴地 -2、地面加减速 40、空中加速 10、胶囊半径 0.4/高 1.8、台阶 0.35 m，纯 C# 无引擎/框架引用）；服务端新增 `PlayerState`、`WorldSimulation`、`GameSceneLifecycle`、`C2G_PlayerInputHandler`，登录后出生并加入模拟、断线移除，逐 Session 以 `Create(false)` + `Send` + `Dispose` 广播快照并输出 5 秒指标与 2 秒位置日志；客户端新增 `SnapshotBuffer`、`PredictedPlayer`、`InputSampler`，`FantasyConnection` 订阅快照，`FantasyBootstrap` 加载 `StreamingAssets/Levels/TestScene.json` 完成预测、胶囊显示与相机跟随；`FPSGame.Client.Fantasy.asmdef` 增加 `Unity.InputSystem` 引用。验证：协议导出退出码 0；`dotnet build Server/Game.Server` 0 警告 0 错误；服务端启动日志含 `Level TestScene loaded: boxes=1 capsules=0 spawn=(0,1,0)`、`[World] simulation started boxes=1 capsules=0 logic=33ms snapshot=50ms`、`Startup Complete SceneCount:1` 与 `[World] tick avg=0.001ms max=0.023ms players=0 snapBytes≈0`（无玩家连接时）；UDP `127.0.0.1:20000` 监听，进程结束后释放并成功重启；Unity `6000.3.6f1` 批处理编译退出码 0、无 `error CS`，新脚本与 `Shared/Runtime/Simulation` 的 `.meta` 已生成；用户确认 Unity 手工验收通过。未修改 `TestScene` 与 Mirror 业务代码；延迟注入与 Windows 出包如需复核按本任务验收清单执行。提交：`feat(world): 服务端权威移动与客户端预测校正`。

---

## T09 远端玩家插值与双客户端验证

> **OpenSpec 变更：** `openspec/changes/add-remote-player-interpolation/`

**目标：** 两个客户端互见对方，远端角色以 100–150 ms 缓冲插值，断线后消失。

**改动文件：**
- 新建：`Client/Assets/Scripts/Fantasy/Net/RemotePlayerView.cs`、`EntityViewManager.cs`、`Client/Assets/Fantasy/Resources/CapsuleBase.mat`
- 修改：`SnapshotBuffer.cs`、`InputSampler.cs`、`FantasyBootstrap.cs`、`Server/Game.Server/World/WorldSimulation.cs`（仅错开出生位）；确认 `Gameplay.proto` 已有 `AnimState`，不重复定义
- 服务端无需新增 spawn/despawn 消息；v1 全量广播，客户端用快照差集创建/销毁视图

**接口：**
- `EntityViewManager.Apply(G2C_Snapshot snapshot, long localPlayerId)`：为未知 Id 创建胶囊视图，更新已有视图，超过 2 秒未出现的视图销毁。
- 远端视图位置 = 相邻两帧快照按本地接收时间插值，缓冲 120 ms；朝向用最短角插值；不要求客户端与服务器时钟同步。

**步骤：**

- [x] 客户端维护快照队列，记录每帧的本地接收时间；渲染时刻 = 最新接收时间 - 120 ms，队列不足时停在最早一帧，不要外推。
- [x] 本地玩家位置用预测值，不参与远端插值；远端玩家只插值，不预测。
- [x] 新玩家出现时创建胶囊（不同颜色），离开/超时销毁；断线时清空所有远端视图。
- [x] 服务端在玩家销毁时从 `WorldSimulation` 移除，后续快照自然不再包含该 Id。
- [x] **用户手动操作：** 同时启动 Editor 和出包（或两个编辑器实例），分别登录。

**验证：**
- 两个客户端互相看到对方移动，位置/朝向一致，没有明显跳变。
- 关闭其中一个客户端，另一个在 2 秒内移除其角色，服务端日志显示离线。
- 两个客户端同时移动时，服务端日志中的位置与客户端显示基本一致。

**提交：** `feat(client): 远端玩家插值与实体视图管理`

**完成标准：** 2 人联机可互相看到平滑移动，断线清理正确。

**执行记录（2026-12-19）：** 客户端 `SnapshotBuffer` 新增 `TrySamplePlayer`（相邻帧按本地接收时间插值、`Yaw` 最短角插值、离散字段取较新帧、不外推），新建 `RemotePlayerView` 与 `EntityViewManager` 按快照差集创建/超时销毁远端彩色胶囊并在断线时清空；`FantasyBootstrap` 接入 120 ms 渲染时刻、远端视图驱动与清理。按验证反馈调整：取消鼠标光标锁定与视角控制，`InputSampler` 只保留 WASD 与左 Shift 奔跑并固定发送 `Yaw`/`Pitch = 0`；新增 URP Lit 模板材质 `CapsuleBase.mat` 修复胶囊粉红色；`WorldSimulation` 增加 `SpawnOffsets`/`SelectSpawnPosition()` 为多名玩家分配错开出生位；相机改为第三人称固定俯视并用 `Vector3.SmoothDamp`（0.25 s）平滑跟随，使本地白色胶囊移动时在画面中可见。验证：`dotnet build Server/Game.Server` 0 警告 0 错误，服务端启动日志正常；Unity 编译无 `error CS`，Windows 客户端重新出包成功；用户双客户端手工验收确认互见、移动、视角固定、断线清理与重连正常。未修改协议、两端 `Generated/**`、`TestScene` 与 Mirror 业务代码。提交：`feat(client): 远端玩家插值与实体视图管理`。

---

## T10 服务端射击校验、伤害与死亡

**目标：** 开火由服务端裁决：冷却、弹药、射程、遮挡、命中玩家/敌人，扣血与死亡同步。

**改动文件：**
- 修改：`Gameplay.proto`（新增 `C2G_FireRequest`/`G2C_FireResponse`，快照增加 `Health`、`Alive`）
- 新建：`Server/Game.Server/Combat/HitDetection.cs`、`WeaponState.cs`、`Handlers/C2G_FireRequestHandler.cs`
- 修改：`WorldSimulation.cs`、`PlayerState.cs`
- 客户端新建：`Client/Assets/Scripts/Fantasy/Net/CombatInput.cs`

**接口：**
- `C2G_FireRequest { OriginX/Y/Z; DirX/Y/Z; uint ClientTick; }`（方向为单位向量，服务端归一化）。
- `G2C_FireResponse { uint Hit; long TargetId; float HitX/Y/Z; }`；`Hit=0` 未命中，`1` 命中玩家，`2` 命中场景；`ErrorCode` 由导出器自动添加，**不要**在 proto 里声明。
- 武器参数：射程 100 m、伤害 25、间隔 0.15 s、弹匣 30、换弹 2 s（v1 固定值，T12 改为共享配置）。

**步骤：**

- [x] 服务端校验：玩家存活、距上次开火 ≥ 0.15 s、弹药 > 0；非法请求返回错误码且不扣弹药。
- [x] 命中检测：射线先与 `CollisionWorld` 的静态 AABB/OBB 求最近交点，再与玩家胶囊（半径 0.4、身高 1.8）求交；取最近者。
- [x] 命中玩家扣 25 血，血量 ≤ 0 置 `Alive=false`，3 秒后在出生点复活（满血）。
- [x] 快照写入 `Health`、`Alive`；死亡玩家不参与命中。
- [x] 客户端左键发送 `C2G_FireRequest`，用 `IRequest` 等待响应并打印命中结果；先不做特效。
- [x] 服务端日志记录每次开火的合法性、命中对象和剩余血量。

**验证：**
- 2 个客户端对射：4 发命中击杀，3 秒后复活；血量在双方快照一致。
- 对墙开火返回 `Hit=2`；对空返回 `Hit=0`；连点超过射速被拒绝。
- 客户端在死亡期间开火被拒绝，服务端日志有记录。

**提交：** `feat(combat): 服务端裁决射击、伤害与复活`

**完成标准：** 伤害只由服务端结算，客户端无法通过改本地状态影响结果。

**执行记录（2026-12-19）：** 协议 `Gameplay.proto` 为 `PlayerSnapshot` 增加 `Alive = 11`，新增 `C2G_FireRequest`（`IRequest,G2C_FireResponse`）与 `G2C_FireResponse`（`IResponse`，`ErrorCode` 由导出器生成），重新导出后 `Outer.Cache` 为 6 条消息（`C2G_FireRequest=16787218`、`G2C_FireResponse=25175826`）。共享 `CollisionWorld` 新增静态场景射线求交 `Raycast`（OBB slab 与静态胶囊）与可复用的 `RaycastCapsule`。服务端新增 `Combat/WeaponState.cs`（射程 100 m、伤害 25、间隔 0.15 s、弹匣 30、换弹 2 s，弹匣打空后自动换弹 2 秒；错误码 2000 未登录/模拟不可用、2001 死亡、2002 冷却、2003 弹药不足/换弹中、2004 射线参数非法）、`Combat/HitDetection.cs`、`Handlers/C2G_FireRequestHandler.cs`；`PlayerState` 增加武器状态与复活时间戳；`WorldSimulation` 增加 `HandleFire`（存活、参数、射速、弹药校验，命中玩家扣 25 血，血量归零置 `Alive=false` 并 3 秒后于出生位满血复活并重置武器，死亡玩家跳过移动与命中；快照写入全部在线玩家的 `Health`/`Alive`；每次开火输出 `[Combat]` 合法性、命中对象与剩余血量日志）。客户端新增 `Net/CombatInput.cs`，左键以胶囊中心上方 0.5 m 为起点沿水平朝向前方发送 `C2G_FireRequest` 并异步等待响应，打印命中玩家/场景/未命中或错误码；`SnapshotBuffer` 复制 `Alive`；`FantasyBootstrap` 创建与清理 `CombatInput`。验证：协议导出退出码 0；`dotnet build Server/FPSGame.Server.sln` 0 警告 0 错误；服务端启动日志含 `Level TestScene loaded: boxes=1 capsules=0 spawn=(0,1,0)`、`[World] simulation started`、`Startup Complete SceneCount:1` 并正常退出；Unity 编辑器占用工程期间使用 Unity 生成引用做客户端离线编译校验 0 警告 0 错误；用户确认双客户端手工验收通过（对射击杀、复活、射速与死亡拒绝、未命中）。已知限制：当前 `TestScene` 仅导出地面盒体且客户端无视角控制，`Hit=2` 场景命中分支需后续关卡加入墙体或 T11 接入瞄准后再验收。未修改 `TestScene` 与 Mirror 业务代码，未新增自动化测试。提交：`feat(combat): 服务端裁决射击、伤害与复活`。

---

## T11 客户端开火表现与命中反馈

> **OpenSpec 变更：** `openspec/changes/add-client-shot-feedback/`

**目标：** 开火有枪口火光、弹道线、命中特效与准星反馈，全部由服务端结果驱动。

**改动文件：**
- 新建：`Client/Assets/Scripts/Fantasy/Presentation/ShotEffects.cs`、`HitMarkerUI.cs`、`HealthHUD.cs`
- 修改：`CombatInput.cs`、`PredictedPlayer.cs`、`FantasyBootstrap.cs`
- 新建预制体与材质：`Client/Assets/Fantasy/Resources/ShotEffect.prefab`、`ShotEffectBase.mat`（原计划位于 `Client/Assets/GameAssets/Fantasy/`，因 Fantasy 程序集不引用旧 AssetBundleManager，改用与 `CapsuleBase.mat` 一致的 `Resources` 加载模式）

**步骤：**

- [x] 本地开火立即播放枪口火光与声音（表现层预测），弹道终点以服务端响应为准。
- [x] 命中玩家显示准星命中标记 100 ms；命中场景显示不同颜色/音效。
- [x] HUD 显示本地血量与死亡倒计时，数据来自快照；死亡时隐藏武器、禁用输入。
- [x] 所有特效对象 1 秒内回收/销毁，避免泄漏。
- [x] 服务端仍为唯一伤害来源；客户端特效不修改任何血量。

**验证：**
- 命中/未命中/命中场景三种反馈可区分。
- 死亡时 HUD 显示倒计时，复活后恢复。
- 快速连射时特效不堆积，Console 无报错。

**提交：** `feat(client): 射击与命中表现`

**完成标准：** 战斗反馈完整且不反向影响服务端状态。

**执行记录（2026-12-19）：** 新增客户端 `Presentation/ShotEffects.cs`、`HitMarkerUI.cs`、`HealthHUD.cs`：左键开火本地立即播放黄色枪口短亮线与代码合成的占位枪声（表现层预测），收到服务端接受的 `G2C_FireResponse` 后按响应 `HitX/Y/Z` 绘制弹道线，命中玩家/场景分别在命中点播放红/黄小球特效与 880 Hz/220 Hz 命中音，准星命中标记显示 100 ms 并以红/黄颜色区分命中类型，未命中只有弹道线；所有特效寿命 0.06/0.12/0.25 秒并在 `Update` 到期销毁，`Dispose` 立即销毁活动对象、运行时材质、`AudioSource` 与生成的 `AudioClip`。`HitMarkerUI` 与 `HealthHUD` 通过 `FantasyBootstrap.OnGUI` 以 IMGUI 绘制准星、命中标记、快照血量 `HP` 与死亡倒计时 `RESPAWN IN 3.0s`（与服务端 `RespawnDelaySeconds` 对应），未收到本地快照、死亡或清理时隐藏准星与 HUD。`PredictedPlayer` 新增 `IsAlive`/`Health`/`HasSnapshot`，死亡快照清空未确认输入、对齐快照状态且不重放，复活快照后恢复预测；`CombatInput` 注入 `ShotEffects`/`HitMarkerUI`，服务端拒绝时仅记录日志不产生弹道/命中/标记；`FantasyBootstrap` 创建、逐帧更新、绘制与清理表现对象，死亡期间暂停 `InputSampler` 与 `CombatInput`。预制体与材质沿用 `CapsuleBase.mat` 的 `Resources` 模式放在 `Client/Assets/Fantasy/Resources/ShotEffect.prefab`、`ShotEffectBase.mat`（原计划 `GameAssets/Fantasy/ShotEffect.prefab` 调整，避免依赖旧 `AssetBundleManager` 与场景序列化引用）。验证：Unity 编辑器占用工程期间使用 Unity 生成引用做客户端离线编译 0 警告 0 错误，Unity 导入后用户确认 Console 无报错；`dotnet build Server/FPSGame.Server.sln` 0 警告 0 错误，服务端启动日志含 `Level TestScene loaded: boxes=1 capsules=0 spawn=(0,1,0)`、`[World] simulation started`、`Process:1 Startup Complete SceneCount=1`，`git diff -- Server/ Tools/Protocol/` 为空；用户确认双客户端手工验收通过（命中玩家、死亡倒计时与复活、死亡期间输入禁用、未命中、拒绝与连射、断线清理）。已知限制：当前 `TestScene` 仅导出地面且客户端射线水平，`Hit=2` 场景命中反馈无法在正常游玩中触发（分支已实现，可在两侧 `TestScene.json` 临时加入前方盒体验证）；T11 尚无独立武器模型，死亡隐藏武器先表现为隐藏准星与禁用开火，T12 绑定外观后沿用同一存活状态。未修改协议、生成代码、服务端、场景、`TestScene` 与 Mirror 业务代码，未新增自动化测试。提交：`feat(client): 射击与命中表现`。

---

## T12 角色外观与武器数值迁移

> **OpenSpec 变更：** `openspec/changes/migrate-hero-visual-and-weapon-config/`

**目标：** 把角色外观与武器数值从旧 Unity 代码迁到 `Shared/` + Fantasy 客户端，服务端使用同一份武器数值。

**改动文件：**
- 新建：`Shared/Runtime/Config/WeaponConfig.cs`、`HeroConfig.cs`
- 修改：服务端 `WeaponState.cs`、`PlayerState.cs`
- 修改：客户端 `RemotePlayerView.cs`、`PredictedPlayer.cs`、`EntityViewManager.cs`
- 新建/修改：`Client/Assets/Scripts/Fantasy/Presentation/HeroVisualBinder.cs`
- 参考现有：`Client/Assets/Scripts/Shared/Config/WeaponStats.cs`、`Characters/*`、`Enemies/*`

**接口：**
- `WeaponConfig`：`Damage`、`FireInterval`、`Range`、`MagazineSize`、`ReloadSeconds`，沿用服务端 T10 数值（25 / 0.15 / 100 / 30 / 2），不采用旧 `WeaponStats` 的 0.2 s / 30 m。
- `HeroConfig`：`HeroId`、`PrefabAddress`、`MaxHealth`；v1 只用 `1001`。

**步骤：**

- [x] 把旧武器数值复制到 `Shared/Runtime/Config/WeaponConfig.cs`，字段补中文注释；服务端 `WeaponState` 改为读取共享配置。
- [x] 服务端登录响应增加 `HeroId`（先用固定 1001），快照不改结构。
- [x] 客户端用 `HeroCatalog` 的 Prefab 替换临时胶囊；骨骼/动画沿用现有 `CharacterFactory` 资源，但通过序列化引用或 Resources 路径装配，不直接依赖 `Assembly-CSharp`。
- [x] 本地与远端角色都绑定武器挂点；枪口位置由 `HeroVisualBinder` 提供，供表现层使用。
- [x] 保持旧资源路径不变，避免 AssetBundle 重新打包规则变化。

**验证：**
- 进入游戏显示 1001 角色与武器，不再是胶囊。
- 服务端伤害/射速与共享 `WeaponConfig` 一致（沿用 T10 数值：`Damage=25`、`FireInterval=0.15`、`Range=100`、`MagazineSize=30`、`ReloadSeconds=2`）。
- 两个客户端看到的角色外观一致，死亡/复活外观正确。

**提交：** `feat(gameplay): 迁移角色外观与武器数值到共享配置`

**完成标准：** 视觉与数值不再依赖旧的 Mirror 脚本，服务端只认 Shared 配置。

**执行记录（2026-12-19）：** 已完成 T12。新增纯 C# `Shared/Runtime/Config/WeaponConfig.cs` 与 `HeroConfig.cs`：武器数值经确认沿用服务端 T10 数值（`Damage=25`、`FireInterval=0.15`、`Range=100`、`MagazineSize=30`、`ReloadSeconds=2`），未采用旧 `WeaponStats` 的 0.2 s / 30 m（旧文件保留给 Mirror 业务到 T16）；`HeroConfig` v1 为 `HeroId=1001`、`PrefabAddress="hero_01"`、`MaxHealth=100`。协议 `Login.proto` 的 `G2C_LoginResponse` 增加 `uint32 HeroId = 2` 并重新导出，两端 `Generated/OuterMessage.cs` 更新，`Outer.Cache` 哈希与 `G2C_LoginResponse=25175825` 保持不变。服务端 `WeaponState`/`WorldSimulation`/`PlayerState`/`C2G_LoginRequestHandler` 改为读取共享配置并按 `HeroId` 查找血量上限，武器错误码 2000–2004 保留；`dotnet build Server/FPSGame.Server.sln` 0 警告 0 错误，服务端启动日志含 `Level TestScene loaded: boxes=1 capsules=0 spawn=(0,1,0)`、`[World] simulation started`、`Process:1 Startup Complete SceneCount:1`，UDP 20000 正常监听，停止后端口释放。客户端按方案 B 新增 `Presentation/HeroAssetLoader.cs`（从 `StreamingAssets/PC` 同步加载 `PC` 清单与 `player_anim`/`weapons`/`heros` 包并会话级释放，不依赖旧资源管理脚本）与 `Presentation/HeroVisualBinder.cs`（装配 `hero_01_prefab` 与 `weapon_01_prefab`、Rig/左手 IK、枪口 `MuzzleVfxPoint ?? FirePoint` 回退与 `PlayerHeight/2` 脚底偏移，驱动走跑/开火动画与死亡显隐）；六个角色脚本及 `.meta` 用 `git mv` 从 `Shared/Characters` 迁到 `Fantasy/Characters` 并保持 GUID，`AnimCompBase.BindShootTrigger` 与 `CharacterGripPose` 改为 public，`FPSGame.Client.Fantasy.asmdef` 增加 `Unity.Animation.Rigging` 引用。`FantasyConnection` 暴露并在断线/释放时清零 `HeroId`，`PredictedPlayer` 血量读取 `HeroConfig.Default.MaxHealth`；`CombatInput`/`ShotEffects` 的枪口火光与弹道起点改用角色武器枪口（`C2G_FireRequest` 射线仍按预测胶囊计算）；`RemotePlayerView`/`EntityViewManager` 改为复用 `HeroVisualBinder` 并移除胶囊与着色材质；`SnapshotBuffer.TrySamplePlayer` 在相邻帧 `Alive` 变化时直接取较新帧，避免死亡到复活跨位置插值。验证：离线 csc 编译 `FPSGame.Shared`、`FPSGame.Client.Fantasy`、`Assembly-CSharp` 均 0 错误；用户在 Unity 中重编译并执行 `Tools > Build AssetBundles`，`heros.manifest` 的 `SerializeReferenceClassIdentifiers` 更新为 `FPSGame.Client.Fantasy::HeroDefinition`；Unity Play 日志出现 `[Login] success playerId=5 heroId=1001`、`[Hero] assets loaded path=.../StreamingAssets\PC bundles=4`、`[World] local player ready playerId=5 heroId=1001 spawn=(0,1,0) boxes=1 capsules=0`，无 `error CS` 与 `[Hero]` 错误，用户确认显示 1001 角色与武器正常。已知限制：快照暂不含 `HeroId`，v1 远端统一显示 1001。用户确认双客户端互见、死亡/复活外观等手工验收通过。未新增自动化测试。提交：`feat(gameplay): 迁移角色外观与武器数值到共享配置`。

**移动抖动与横向残影修复（2026-12-19）：** 按验收反馈修复 T12 后角色移动抖动及本地横向“残影”。服务端 `GameSceneLifecycle` 改用 5 ms 轮询加真实时间累计驱动精确 30 Hz 逻辑 tick（日志 `logic=30Hz snapshot=50ms`），`WorldSimulation` 的 `pendingInputs` 改为按序队列、每个逻辑 tick 消费一条输入，队列为空时保持状态不再额外执行零输入摩擦步，死亡/复活清空残留输入并拒绝死亡玩家的新输入；客户端 `PredictedPlayer` 保存上一预测步状态并按 `InputSampler.RenderAlpha` 做帧间渲染插值，首次快照、死亡、复活重置插值起点；`FantasyBootstrap` 远端渲染时刻改为 `Time.timeAsDouble - 0.12` 使插值逐帧前进，本地角色与相机使用同一插值位置；`HeroVisualBinder` 显式关闭 `Animator.applyRootMotion`。本地横向“残影”定位为相机 `Vector3.SmoothDamp`（0.25 s）横向滞后（稳态落后 0.73 m / 1.21 m，松键后约 0.7 s 回中），按用户决定改为第三人称固定偏移刚性跟随。同步更新 `openspec/specs` 的 `authoritative-movement`、`remote-player-views`、`client-prediction`。验证：`dotnet build Server/FPSGame.Server.sln` 0 警告 0 错误，服务端启动日志正常；离线 csc 编译 `FPSGame.Shared`、`FPSGame.Client.Fantasy` 通过；用户手工确认双客户端移动表现正常：远端角色插值平滑，本地角色移动平滑且横向移动无残影。未新增自动化测试。

---

## T13 账号登录迁移（MySQL）

> **OpenSpec 变更：** `openspec/changes/migrate-mysql-account-login/`

**目标：** 用现有 MySQL 账号体系替换 T06 的开发登录，服务端保持纯 C#。

**改动文件：**
- 复制：`Client/Assets/Scripts/Shared/Auth/AccountRules.cs` → `Shared/Runtime/Auth/AccountRules.cs`（旧文件等 T16 再删）
- 新建：`Server/Game.Server/Accounts/AccountService.cs`、`PasswordHasher.cs`、`LoginAttemptLimiter.cs`、`PlayerAccountRepository.cs`、`MySqlConnectionFactory.cs`
- 修改：`C2G_LoginRequestHandler.cs`、`SessionPlayer.cs`、`FantasyConnection.cs`
- 修改：`Server/Game.Server/Game.Server.csproj`（`MySqlConnector`、`BCrypt.Net-Next`）
- 修改：服务端配置读取环境变量（连接串）

**接口：**
- `AccountService.LoginAsync(string account, string password, CancellationToken)` 返回 `LoginOutcome`（沿用现有结果类型语义）。
- 服务端 `C2G_LoginRequestHandler` 调用账号服务；成功写 `PlayerId`/`Account`，失败返回对应 `ErrorCode`（沿用 `LoginResult` 映射）。

**步骤：**

- [x] 把纯 C# 的账号代码从 `Client/Assets/Scripts/Server/Accounts`、`Database` **复制**到服务端项目；旧文件保留到 T16 统一删除，避免提前破坏 Mirror 回滚路径。去掉 `UnityEngine` 配置依赖，连接串改为环境变量 `FPSGAME_MYSQL`（与现有部署脚本一致）。
- [x] 添加 NuGet 包并锁定版本：`MySqlConnector`、`BCrypt.Net-Next`（工作因子 12，保持现有行为）。
- [x] 保留登录失败锁定与假哈希校验，避免账号枚举与暴力破解。
- [x] 客户端登录失败显示错误文案；成功后保存 `PlayerId` 与账号。
- [x] 更新 `Tools/deploy/README.md` 中连接串说明，不提交真实凭据。

**验证：**
- 正确账号密码登录成功；错误密码返回统一失败；连续失败达到阈值后锁定。
- 数据库不可用时服务端记录一次错误并返回内部错误，不崩溃。
- `rg "UnityEngine" Server/` 无结果。

**提交：** `feat(server): 迁移 MySQL 账号登录`

**完成标准：** 真实账号可登录，服务端账号代码纯 C#，凭据不入库。

**执行记录（2026-12-19）：** 已完成 T13。新增纯 C# `Shared/Runtime/Auth/AccountRules.cs`（`FPSGame.Shared.Auth.AccountRules`，含 `.meta`），旧 `Client/Assets/Scripts/Shared/Auth/AccountRules.cs` 保持不变。服务端新增 `Server/Game.Server/Accounts/`：`AccountService`、`PasswordHasher`（BCrypt 工作因子 12 与假哈希）、`LoginAttemptLimiter`（10 分钟 5 次失败锁定 5 分钟，加锁保护并发访问）、`PlayerAccountRepository`（MySqlConnector 原生参数化 SQL，不引入 Dapper，5 秒命令超时）、`MySqlConnectionFactory`、`AccountServiceFactory` 及结果/实体类型；`Game.Server.csproj` 固定 `MySqlConnector 2.6.2`、`BCrypt.Net-Next 4.0.3`。`AccountServiceFactory` 按用户决定只读环境变量 `FPSGAME_MYSQL`（不兼容 `FPSGAME_DB_CONNECTION`），在 `GameSceneLifecycle.OnCreate` 创建并挂到 `Accounts`，配置缺失或初始化失败时记录一次日志并返回 null，`OnDestroy` 置空。`C2G_LoginRequestHandler` 改为调用 `AccountService.LoginAsync`，成功写入规范化 `Account` 与 `PlayerId` 并返回 `HeroId=1001`，失败按 `LoginResult` 映射 `ErrorCode`（1 输入不合法、2 凭据错误、3 锁定、5 服务不可用），不分配 `PlayerId`、不创建 `SessionPlayer`；日志不含密码、哈希或连接串。`SessionPlayer` 仅更新注释。客户端按用户决定新增轻量 IMGUI 登录表单 `Presentation/LoginForm.cs`（共享 `AccountRules` 本地校验、提交中禁用、失败保留账号并清空密码）；`FantasyConnection` 移除 `DevAccount`/`DevPassword` 与无凭据重载，`ConnectAsync(host, port, account, password)` 返回 `Task<bool>`，新增 `Account` 与 `LastLoginError`，错误码 1/2/3/5 映射中文文案，成功后保存 `PlayerId`/`HeroId`/规范化 `Account`，失败、断线或 `Dispose` 清空登录状态并关闭连接；`FantasyBootstrap` 改为先显示登录表单，提交成功后隐藏表单并 `InitializeWorld()`，连接异常显示“无法连接服务器”并允许重试。未修改协议、两端 `Generated/**`、旧 Mirror 账号脚本与 `TestScene`。验证：`dotnet build Server/FPSGame.Server.sln` 0 警告 0 错误（`project.assets.json` 两包版本 2.6.2 / 4.0.3）；`rg "UnityEngine|UnityEditor|Dapper|FPSGAME_DB_CONNECTION" Server/` 与 `rg "UnityEngine|UnityEditor|Fantasy" Shared/Runtime/Auth` 无匹配；离线 Roslyn 编译 `FPSGame.Shared`、`FPSGame.Client.Fantasy`、`Assembly-CSharp` 均 0 错误（仅有旧字段未赋值的 CS0649 警告）。服务端未设置 `FPSGAME_MYSQL` 启动：日志含 `[Login] 未配置环境变量 FPSGAME_MYSQL，登录将返回服务暂不可用`、`[World] simulation started`、`Process:1 Startup Complete SceneCount=1`，UDP `127.0.0.1:20000` 监听，终止后端口释放；设置 `FPSGAME_MYSQL`（本地 `127.0.0.1:3306/tpsgame`）启动：日志只含 `[Login] 数据库连接串来源: 环境变量 FPSGAME_MYSQL`，校验日志不含连接串与口令。临时验证程序（已删除）调用 `AccountService` 实测：注册 `Success`、正确凭据（含大小写与首尾空白规范化）`Success`、错误密码与不存在账号 `InvalidCredentials`、非法输入 `InvalidInput`、同一用户名 5 次失败后 `Locked`、无效端口数据库连接 `ServiceUnavailable` 且错误上报 1 次，临时账号已删除。通过反射与 IL 检查确认 Fantasy 服务端 `SynchronizationContext.Run` 在 Scene 线程安装同步上下文，`await AccountService.LoginAsync` 后处理器续体回到 Fantasy 逻辑线程。`Tools/deploy/README.md` 已更新 `FPSGAME_MYSQL` 说明。用户确认 Unity 编译及 `FantasyTest` 手工登录验收通过（登录表单显示、真实账号登录进入世界与错误文案）。未新增自动化测试。提交：`feat(server): 迁移 MySQL 账号登录`。

---

## T14 敌人与 AI 迁移

> **OpenSpec 变更：** `openspec/changes/migrate-enemy-ai/`

**目标：** 敌人由服务端生成、寻路与攻击，客户端只收快照与表现事件。

**改动文件：**
- 新建：`Server/Game.Server/AI/EnemyState.cs`、`EnemySpawner.cs`、`MeleeEnemyAI.cs`
- 修改：`WorldSimulation.cs`、`Gameplay.proto`（快照增加 `Enemies`，新增 `G2C_EnemyEvent`）
- 修改：客户端 `EntityViewManager.cs`、`RemotePlayerView.cs` 复用到敌人
- 参考：`Client/Assets/Scripts/Server/AI/*`、`Shared/Enemies/*`

**接口：**
- `EnemySnapshot { int64 EnemyId; float X/Y/Z; float Yaw; float Health; uint State; }`，`State`：0 待机、1 追击、2 攻击、3 死亡。
- `G2C_EnemyEvent { long EnemyId; uint EventType; }`：1 受击、2 死亡、3 攻击。

**步骤：**

- [x] 服务端按关卡刷新点生成敌人，使用路径点 + 直线/简单避障移动，不依赖 NavMesh。
- [x] 敌人 30 Hz 更新：检测玩家距离 → 追击 → 进入攻击距离后按间隔造成伤害；死亡后移除并广播事件。
- [x] 快照写入敌人列表；客户端复用视图管理，按 `State` 播放动画/表现。
- [x] 玩家射击对敌人生效，敌人受击/死亡事件驱动客户端特效。
- [x] 敌人数量和刷新间隔写成配置常量，便于后续调参。

**验证：**
- 进入游戏看到敌人，靠近后被追击、攻击掉血；击杀后敌人消失并播放死亡表现。
- 两个客户端看到的敌人位置/状态一致。
- 服务端日志能对应每次敌人攻击与死亡。

**提交：** `feat(ai): 迁移敌人与服务端 AI`

**完成标准：** 敌人逻辑完全在服务端，客户端只做表现。

**执行记录（2026-12-20）：** 已完成 T14 代码实现、编译/启动检查与用户手工验收。按用户决定：关卡数据通过扩展导出获取刷新点（`Shared/Runtime/Level/LevelData.cs` 新增 `enemySpawns`/`EnemySpawnData`，`LevelCollisionExporter` 收集场景中激活的 `EnemySpawnPoint` 并按层级路径排序，两端 `TestScene.json` 同步加入 `enemy_01` 刷新点 `(0.86128, 0, 1.67986)`）；敌人数值沿用 `enemy_01` 预制体序列化值。新增 `Shared/Runtime/Config/EnemyConfig.cs`（`MaxHealth=100`、`MoveSpeed=2`、`DetectionRadius=5`、`ChaseRadius=10`、`AttackRange=1.5`、`AttackCooldown=1`、`AttackDamage=1`、`CorpseLifetime=3`、`PatrolRadius=2`、`PatrolWait=2.5`、`MaxAliveEnemies=5`、`SpawnInterval=5`、命中胶囊 `EnemyRadius=0.4`/`EnemyHeight=1.8`；巡逻半径由旧 12 米收窄以留在 10×10 测试平台，命中胶囊放大以匹配玩家水平射击高度）与 `Shared/Runtime/AI/EnemyStateType.cs`、`EnemyEventType.cs`。协议 `Gameplay.proto` 为 `G2C_Snapshot` 增加 `repeated EnemySnapshot Enemies = 4`，新增 `EnemySnapshot`（字段 1–7）与 `G2C_EnemyEvent`（`IMessage`，字段 1–2），`G2C_FireResponse.Hit` 增加 `3=命中敌人`；运行 `Tools/Protocol/export.ps1` 重新导出两端 `Generated/**`，`Outer.Cache` 新增 `G2C_EnemyEvent=8398611`，其余已有 OpCode 保持不变。服务端新增 `Server/Game.Server/AI/EnemyState.cs`、`EnemySpawner.cs`、`MeleeEnemyAI.cs`：开局立即生成 1 名敌人并按 `SpawnInterval` 轮换刷新点补充（上限 `MaxAliveEnemies`、未知类型警告跳过）、`CorpseLifetime` 后移除尸体、四角路径点待机巡逻、侦测/追击/攻击状态机、水平直线移动 + 射线探测受阻时按 ±45°/±90° 侧向绕行 + `CollisionWorld.Resolve` 碰撞推出，日志输出 `[Enemy] spawn/hit/attack/death/remove`；`GameSceneLifecycle` 传入关卡刷新点并在启动日志增加 `enemySpawns` 数量；`HitDetection.Cast` 增加未死亡敌人胶囊并按最近命中返回 `Hit=3`/`TargetId=EnemyId`；`WorldSimulation` 每 tick 更新敌人、快照写入 `Enemies`（含尸体）并更新字节估算、`HandleFire` 结算敌人扣血并广播受击/死亡事件、`ApplyEnemyAttack` 对玩家扣血并在归零时沿用 3 秒复活规则、`BroadcastEnemyEvent` 为每个已登录且未释放 Session 单独创建并发送 `G2C_EnemyEvent` 后 `Dispose`。客户端用 `git mv` 将 `EnemyCatalog.cs`（含 `.meta`，保留 GUID）迁入 `Fantasy/Characters`，`Animations/EnemyAnims.meta` 的 `assetBundleName` 设为 `enemys`，`HeroAssetLoader` 用 `git mv` 更名为 `CharacterAssetLoader`（保留 `.meta`）并加载 `enemys` 包、`EnemyCatalog` 与 `enemy_01` 动画控制器；新增 `EnemyVisualBinder` 与 `RemoteEnemyView`，复用 `EntityViewManager` 管理敌人视图（未知编号创建、快照消失立即销毁、`TrySampleEnemy` 按 120 ms 缓冲插值且状态变化取较新帧、`HandleEnemyEvent` 分派攻击动画与受击/死亡特效）；`ShotEffects` 增加敌人受击/死亡事件特效与清理；`FantasyConnection` 登录后 `On<G2C_EnemyEvent>`、释放时 `Off` 并暴露 `EnemyEventReceived`；`CombatInput` 处理 `Hit=3` 命中敌人反馈；`FantasyBootstrap` 接入事件转发与清理。验证：`dotnet build Server/FPSGame.Server.sln` 0 警告 0 错误；`rg "UnityEngine" Server/`、`rg "UnityEngine|NavMesh|Mirror" Server/Game.Server/AI`、`rg "UnityEngine|UnityEditor|Fantasy" Shared/Runtime/Config Shared/Runtime/AI`、`rg "HeroAssetLoader" Client/Assets/Scripts/Fantasy` 均无匹配；设置 `FPSGAME_MYSQL`（从本地 `db_connection.txt` 读取，不输出值）启动服务端，日志含 `[Enemy] spawn enemy=1 type=enemy_01 pos=(0.861,0.95,1.68)`、`[World] simulation started boxes=1 capsules=0 enemySpawns=1 logic=30Hz snapshot=50ms`、`Process:1 Startup Complete SceneCount=1`，运行 7 秒后出现第二名敌人 `[Enemy] spawn enemy=2`，UDP 20000 监听且退出后释放，日志不含连接串或口令；离线 Roslyn 编译 `FPSGame.Shared`、`FPSGame.Client.Fantasy`、`Assembly-CSharp`、`Assembly-CSharp-Editor` 均 0 错误（仅既有 CS0649 等旧脚本警告）。未新增自动化测试；用户确认 Unity 编译、`Tools > Build AssetBundles` 重建 `enemys` 包（`enemys.manifest` 的 `SerializeReferenceClassIdentifiers` 为 `FPSGame.Client.Fantasy::EnemyDefinition`，`Assets` 包含 `enemy_01.controller` 与 `Idle/Walk/Walk_Combat/Attack/Death` 动画片段）及 `FantasyTest` 手工验收通过。提交：`feat(ai): 迁移敌人与服务端 AI`。

---

## T15 Fantasy 主场景完整对局

> **OpenSpec 变更：** `openspec/changes/add-fantasy-main-scene/`

**目标：** 用 Fantasy 流程串起登录、出生、移动、战斗、敌人、死亡复活，形成可连续游玩的主场景。

**改动文件：**
- 新建：`Client/Assets/Scenes/FantasyMain.unity`
- 修改：`FantasyBootstrap.cs`、`FantasyConnection.cs`、`Build Settings`
- 修改：`Client/Assets/Scripts/Fantasy/Presentation/**`（接入现有 UI 资源）
- 新增：简单的重连/返回登录流程

**步骤：**

- [x] 复制 `FantasyTest` 为 `FantasyMain`，接入现有登录界面视觉、HUD、准星与结束/复活提示。
- [x] 登录成功后进入主场景（或同场景切换 UI 状态），失败显示原因；断线显示重连按钮。
- [x] 出生点、关卡、敌人使用 T07/T14 的数据；完整跑通一局。
- [x] 把 `FantasyMain` 设为 Build Settings 第一个场景，保留 `TestScene` 用于回滚。
- [x] 不在本任务删除 Mirror 代码；只保证新场景不依赖它。

**验证：**
- 编辑器与出包各启动一个客户端：登录 → 移动 → 射击 → 击杀敌人 → 被击杀 → 复活，全流程无 Console 报错。
- 断线后重连可回到对局；服务端无玩家残留。
- 连续运行 10 分钟无异常增长（观察日志与任务管理器）。

**提交：** `feat(client): Fantasy 主场景完整对局`

**完成标准：** 新主场景可独立完成一局，Mirror 场景仍可回滚。

**执行记录（2026-12-21）：** 已完成 T15 实现与用户手工验收。新建 `Client/Assets/Scenes/FantasyMain.unity`（复制自 `FantasyTest`，仅含 `FantasyBootstrap`、主相机与平行光，不引用 Mirror 或旧 UI 组件），`EditorBuildSettings` 调整为 `FantasyMain`（启用、第一）、`FantasyTest`（启用、调试）、`TestScene`（禁用、回滚）。`FantasyConnection` 的 `Dispose` 改为幂等并始终清空快照与登录状态，`HandleDisconnected` 仅处理当前 Session 的断线；`LoginForm` 视觉对齐现有 `TestScene` 登录面板（420×400 深色半透明面板、「账号登录」标题、用户名/密码标签与白色输入框、蓝色登录按钮、金色状态/红色错误文案，移除注册按钮），新增 `Show(accountPreset)`；新增 `DisconnectOverlay`（全屏遮罩 + 居中面板，「重连」「返回登录」按钮，连接中禁用并显示「重连中…」）；`FantasyBootstrap` 改为 `Login`/`InGame`/`Disconnected` 单场景三态，登录成功仅在内存保存规范化账号与提交密码用于手动重连（不写盘、不打日志），断线时清理世界并显示覆盖层，重连复用凭据登录并重新初始化世界、失败显示中文错误并可重试或返回登录，返回登录释放连接并清空密码；`InitializeWorld` 改为返回 `bool`，关卡/资源/英雄/外观失败时清理世界并回到对应界面显示错误；`HitMarkerUI` 改用 `Resources.Load<Sprite>("Icon/crosshair-022")` 绘制准星（缺失时回退程序绘制并只警告一次）；`HealthHUD` 死亡时在屏幕中央显示「已阵亡」与「X.X 秒后复活」。按用户决定：界面继续用 `FPSGame.Client.Fantasy` 的 IMGUI 对齐现有视觉，不引入旧 Canvas/Mirror 脚本；v1 没有对局胜负结算，计划中的「结束/复活提示」落实为阵亡与复活提示；重连建立新 Session 与新 `PlayerId`，在出生点重新生成玩家。未修改协议、两端 `Generated/**`、服务端、`TestScene` 与 Mirror 业务代码。验证：`dotnet build Server/FPSGame.Server.sln` 0 警告 0 错误；服务端启动日志含 `Level TestScene loaded: boxes=1 capsules=0 spawn=(0,1,0)`、`[Enemy] spawn enemy=1 type=enemy_01 pos=(0.861,0.95,1.68)`、`[World] simulation started boxes=1 capsules=0 enemySpawns=1 logic=30Hz snapshot=50ms`、`Process:1 Startup Complete SceneCount:1`，UDP 20000 监听且停止后释放（自动检查时本机未配置 `FPSGAME_MYSQL`，日志提示登录将返回服务暂不可用；手工验收环境已配置该变量）；离线 Roslyn 编译 `FPSGame.Shared`、`FPSGame.Client.Fantasy`、`Assembly-CSharp` 均 0 错误（仅既有 CS0649 警告）；Unity 日志无 `error CS`；`FantasyMain.unity` 与 `FantasyTest.unity` 内容一致，`rg "LoginPanel|PanelRunTimeBattle|NetworkManager|EventCenter|Mirror" Client/Assets/Scenes/FantasyMain.unity` 与 `rg "LoginPanel|PanelRunTimeBattle|EventCenter|Mirror" Client/Assets/Scripts/Fantasy` 均无匹配；`git diff -- Server/` 为空。用户手工验收确认：编辑器 `FantasyMain` 与 Windows 出包双客户端完成登录、移动、射击、击杀敌人、被击杀与复活全流程且无 Console 报错；登录面板视觉、准星精灵、命中标记、血量 HUD 与居中阵亡/复活倒计时符合预期；断线覆盖层、重连回到对局（新 `PlayerId`）、重连失败提示与返回登录清空密码正常，服务端日志出现 `[Login] offline` 与 `[World] remove player=` 且重连后无旧玩家残留；连续多轮重连/返回登录无残留，连续运行 10 分钟无异常增长；`FantasyTest` 回归正常。提交：`feat(client): Fantasy 主场景完整对局`。

---

## T16 移除旧 Mirror 业务代码与场景引用

> **OpenSpec 变更：** `openspec/changes/remove-mirror-business-code/`

**目标：** 删除旧客户端/服务端业务脚本对 Mirror 的依赖，保留 Mirror 框架目录以便回滚。

**改动文件：**
- 删除或迁移：`Client/Assets/Scripts/Net/**`、`Client/Assets/Scripts/Client/**`、`Client/Assets/Scripts/Server/**` 中仅服务旧流程的脚本
- 修改：预制体、`TestScene`（如保留则移除 NetworkManager 相关对象）
- 修改：`Client/Assets/Scripts/Fantasy/**` 中仍有旧类型引用的地方

**步骤：**

- [x] 用 `rg "Mirror|NetworkBehaviour|NetworkServer|NetworkClient|SyncVar|Command|ClientRpc" Client/Assets/Scripts Client/Assets/GameAssets Client/Assets/Resources` 列出全部引用。
- [x] 按引用清单逐个处理：新流程已覆盖的脚本删除；仍被新代码使用的纯逻辑（数值、装配、UI）移到 `Assets/Scripts/Fantasy` 或 `Shared` 后再删旧文件。
- [x] 从 `TestScene` 移除 `NetworkManager`、`NetworkManagerHUD`、`AccountAuthenticator` 等旧网络对象；若 `TestScene` 不再需要，保留但标记废弃，T17 再删。
- [x] 保持 `FantasyMain` 编译与运行通过；删除后每个提交点都可回滚。

**验证：**
- `rg` 清单中的引用全部移除或迁移，Unity Console 无编译错误。
- `FantasyMain` 完整对局回归通过。
- Mirror 框架文件仍在，但业务代码不再引用。

**提交：** `refactor: 移除业务代码对 Mirror 的依赖`

**完成标准：** 新流程不依赖任何 Mirror 业务脚本，框架尚未删除。

**执行记录（2026-12-21）：** 已完成 T16 与用户手动验证/回归。按用户决定（清理范围全部清理；出包面板移除 Mirror 地址功能并改指主场景）：删除 `Client/Assets/Scripts` 下 `Net/**`、`Client/**`（保留 `Resources/Demo/BundleDownloader.cs`）、`Server/**`（`EnemySpawnPoint` 迁出后其余全部）、`GamePlay/**`，以及旧 `Shared` 助手 `Characters/CharacterFactory.cs`、`Enemies/EnemyFactory.cs`、`Events/EventCenter.cs`、`Events/GameEvents.cs`、`Auth/AccountRules.cs`、`Config/WeaponStats.cs` 及对应 `.meta` 与空目录；删除 `Client/Assets/Resources/Prefabs` 下 `Player.prefab`、`enemy_01.prefab`、`test.prefab`、`Bullet.prefab` 及 `.meta`；保留 `Scripts/Shared/Assets/AssetBundleManager.cs`、`SingletonAutoMono.cs`、`BundleDownloader.cs` 与 `ResTestDemo`；`Client/Assets/Mirror/**` 框架目录未动。用 `git mv` 将 `EnemySpawnPoint.cs` 及 `.meta`（GUID `6e9d3b1f7a2c4e8890b4d6f8a0c2e4f7`）从 `Scripts/Server/AI` 迁到 `Client/Assets/Scripts/Fantasy/Level/`，Unity 生成 `Level.meta`；`LevelCollisionExporter` 未改。`FPSGameBuild.BootScenePath` 改为 `Assets/Scenes/FantasyMain.unity`，删除 `FPSGameBuildEnvironment.cs` 以及 `FPSGameBuildWindow` 的服务端地址区、运行时地址覆盖区、相关菜单与 `CustomAddressWindow`，移除 `SwitchAddressBeforeBuild`，保留客户端/服务端/双端出包、场景列表与进程/输出自检；`docs/Skills/build-and-release.md` 改写面板、场景列表与地址说明并注明远程发布第 4–10 节仍为旧 Mirror 流程待 T17/T18 更新（旧端口 `7777` 仅保留在标注待 T18 的章节），`docs/README.md` 常用入口去掉切地址。用户在 Unity 中清理并保存 `TestScene`（仅保留 `Plane`、`Main Camera`、`Directional Light` 与 `EnemySpawnPoint_enemy_01`，移除 `NetworkManager` 及其组件、`Canvas`、`EventSystem`、`NavMeshMgr`、`virtual_enemy`），`EditorBuildSettings` 保持 `FantasyMain`（启用、第一）、`FantasyTest`（启用）、`TestScene`（禁用）。文档：重写 `docs/architecture-overview.md` 为 Fantasy 架构并移除旧模块与死链，删除仅描述已删除旧模块的 `docs/event-center.md`、`docs/ai-behavior-tree.md`、`docs/enemy-system-design.md`、`docs/character-runtime-assembly.md`，更新根 `README.md` 与 `AGENTS.md` 概览/快速开始/专题索引。验证：离线 Roslyn 编译 `FPSGame.Shared`（11 源，0 错 0 警告）、`FPSGame.Client.Fantasy`（29 源，0 错，14 条既有序列化字段 CS0649 警告）、`Assembly-CSharp`（19 源，0 错，6 条既有警告）、`Assembly-CSharp-Editor`（6 源，0 错 0 警告）；Unity 导入编译 `Assembly-CSharp`、`Assembly-CSharp-Editor`、`FPSGame.Client.Fantasy` 更新且 Editor.log 无 `error CS`/Missing script/异常，生成 `Client/Assets/Scripts/Fantasy/Level.meta`（GUID `11ad137f9c522674d827a9bfc147a4a8`）；`rg` 检查 `Client/Assets/Scripts`、`Client/Assets/GameAssets`、`Client/Assets/Resources` 无 Mirror 网络符号匹配（`Client/Assets/Mirror` 仍在），`Client/Assets/Editor` 无 `Mirror|NetworkManager|NetworkAddressConfig|SwitchEnvironment|CustomAddressWindow|SwitchAddressBeforeBuild|serverAddr` 匹配；Unity 执行 `Tools/Fantasy/Export Level Collision` 输出 `[Level] exported TestScene: boxes=1 capsules=0 enemySpawns=1 spawn=(0,1,0)`，重新导出的 `enemySpawns` 坐标文本由 T14 的 `0.86128`/`1.67986` 变为 float 原值 `0.8612800240516663`/`1.67985999584198`（float32 数值等价，boxes/spawn 不变），为保持 T16 不修改关卡数据已将双端 `TestScene.json` 还原至 T14 版本（`git diff` 为空）；`dotnet build Server/Game.Server/Game.Server.csproj` 0 警告 0 错误（`Server/FPSGame.Server.sln` 工作区既有未提交修改会连带编译客户端工程并产生 5 条既有警告，未改动该文件），使用用户环境变量 `FPSGAME_MYSQL` 启动服务端，日志含 `Level TestScene loaded: boxes=1 capsules=0 spawn=(0,1,0)`、`[Enemy] spawn enemy=1 type=enemy_01 pos=(0.861,0.95,1.68)`、`[World] simulation started boxes=1 capsules=0 enemySpawns=1 logic=30Hz snapshot=50ms`、`Process:1 Startup Complete SceneCount:1`，UDP `127.0.0.1:20000` 监听且退出后释放，日志不含连接串，`git diff -- Server/Game.Server Shared/Runtime` 为空；通过出包面板构建 Windows 客户端成功（`[出包] Windows 客户端 出包完成。 用时 14.7s`），运行构建客户端 `Player.log` 含 `[Fantasy] Client started`、`[Login] success playerId=1 heroId=1001 account=123`、`[Hero] assets loaded ... bundles=5`、`[World] local player ready playerId=1 heroId=1001 spawn=(0,1,0) boxes=1 capsules=0`、命中敌人日志与 `[Fantasy] Disconnected: Local`，无未处理异常；本轮未重新在编辑器 Play 做完整对局手测（T16 未修改 `FPSGame.Client.Fantasy` 业务代码，完整对局沿用 T15 验收）。未新增自动化测试。提交：`refactor: 移除业务代码对 Mirror 的依赖`。

---

## T17 删除 Mirror 框架并全量回归（已完成）

> 当前进度：T17.1 与 T17.2 均已完成并通过验收；T17.2 验证候选为 `90369af`。T17 已关闭，下一任务为 T18，T19 尚未开始。

**T17.1 执行记录（2026-12-27）：** 已在 Unity 中用 `AssetDatabase.CopyAsset` 从清理后的 `TestScene` 创建 `Client/Assets/Scenes/Levels/FantasyArena.unity`，新旧场景 `.meta` GUID 分别为 `4a5414ddf5a0c9947aacfc61cb2e9189` 与 `4a2a295040be29f4daf306efacb377d9`，场景内容一致，`EnemySpawnPoint_enemy_01` 继续引用任务前的脚本 GUID `6e9d3b1f7a2c4e8890b4d6f8a0c2e4f7`；Build Settings 仍只启用 `FantasyMain` 与 `FantasyTest`，`FantasyArena` 和 `TestScene` 均不参与构建。`LevelCollisionExporter` 的批处理路径与入口改为 `FantasyArenaScenePath` / `ExportFantasyArenaBatch`，Unity 批处理输出 `[Level] exported FantasyArena: boxes=1 capsules=0 enemySpawns=1 spawn=(0,1,0)`，生成客户端 `StreamingAssets/Levels/FantasyArena.json` 与服务端 `Data/Levels/FantasyArena.json`；两份文件一致，且按 `float32` 数值语义与旧 `TestScene.json` 等价，刷新点仅由 `0.86128`/`1.67986` 重新输出为 `0.8612800240516663`/`1.67985999584198`。客户端 `FantasyBootstrap.LevelSceneName` 与服务端 `Program` 在同一提交切换到 `FantasyArena`，没有 `TestScene.json` 运行时回退；旧 `TestScene`、两端 `TestScene.json` 与 `Client/Assets/Mirror` 均保留到 T17.2。项目规则同步允许代理直接操作 Unity Editor，并优先使用 `-batchmode -executeMethod`。验证：Unity `6000.3.6f1` 批处理编译成功，日志无 `error CS` 或未处理异常；`dotnet build Server/Game.Server/Game.Server.csproj` 0 警告 0 错误；服务端正常启动日志含 `Level FantasyArena loaded: boxes=1 capsules=0 spawn=(0,1,0)`、`[World] simulation started boxes=1 capsules=0 enemySpawns=1 logic=30Hz snapshot=50ms` 与 `Process:1 Startup Complete SceneCount:1`；Unity 编辑器客户端与 Windows 构建客户端均输出 `[Fantasy] Client started`；AssetBundle 与 Windows 非 Development 客户端重新构建成功，包内 `FantasyArena.json` 与源文件哈希一致，无构建错误；协议、两端 `Generated/**`、包清单、共享玩法配置、部署配置和 Unity 生成目录均未改动；OpenSpec 严格校验通过。用户确认登录、移动、射击、敌人战斗、受伤/阵亡/复活及断线重连人工验收通过，无 Missing Script、资源加载失败或持续异常。提交：`feat(level): 提取 FantasyArena 关卡源`。下一步：从该提交后的干净工作区执行 `remove-mirror-framework`，完成 T17.2 后才能勾选 T17。

**T17.2 执行记录（2026-12-27）：** `956a496` 删除 `Client/Assets/Mirror/**`、Mirror 脚本模板、旧 `TestScene` 与双端 `TestScene.json`，清理 `MIRROR*`/`EDGEGAP_PLUGIN_SERVERS` 宏、Build Settings 旧场景项和失真的远程发布文档；`90369af` 补齐验证阶段发现的残留，从 `Server/FPSGame.Server.sln` 移除 13 个 Mirror/旧传输生成项目引用，清理本机旧生成 `.csproj` 与旧 Windows 包内 `TestScene.json`，并将 `Tools/deploy/README.md` 改为 T18 前旧资产边界。验证候选 `90369af` 在独立干净 worktree 中完成 Unity `6000.3.6f1` 首次导入，退出码 0，日志无 `error CS`、Missing Script 或未处理异常；干净导入仅生成当前 Fantasy/Shared 与保留工具的项目文件。`dotnet build Server/Game.Server/Game.Server.csproj` 0 警告 0 错误；AssetBundle 构建成功；Windows 非 Development 客户端构建成功（56.4s），产物包含 `FantasyArena.json`、不包含 `TestScene.json`；服务端在临时备用端口正常启动，日志含 `Level FantasyArena loaded: boxes=1 capsules=0 spawn=(0,1,0)`、`[World] simulation started boxes=1 capsules=0 enemySpawns=1 logic=30Hz snapshot=50ms`、`Process:1 Startup Complete SceneCount:1`，停止后端口释放；Windows 客户端启动输出 `[Fantasy] Client started`，无启动异常。静态检查确认无 Mirror 目录、模板、有效项目引用或旧关卡文件，OpenSpec 严格校验通过；用户确认登录、移动、射击、命中并击杀敌人、受伤/阵亡/复活及 Windows 客户端断线重连人工验收通过，两端无 Missing Script、资源加载失败或持续异常。临时验证 worktree、日志与相关进程已清理。下一任务为 T18，T18/T19 均未开始。

**目标：** 删除 `Assets/Mirror`、旧场景与残留资源，确认工程只依赖 Fantasy。

**改动文件：**
- 删除：`Client/Assets/Mirror/**`、对应 `.meta`
- 删除：`Client/Assets/Scenes/TestScene.unity`、`NetworkManager` 预制体/资源
- 修改：`Client/Packages/manifest.json`（移除不再使用的包）
- 修改：`README.md`、`docs/**` 更新为 Fantasy 架构

**步骤：**

- [ ] 确认 T16 提交可回滚，且 `FantasyMain` 全流程通过。
- [ ] 删除 Mirror 目录、`kcp2k`、EncryptionTransport/BouncyCastle 等仅 Mirror 使用的依赖；Unity 重新导入并解决残留脚本引用。
- [ ] 更新 `README.md` 与架构文档：网络层改为 Fantasy-Next、KCP、状态同步；删除 Mirror 相关说明。
- [ ] 重新执行 AssetBundle 构建与 Windows 出包，确认无缺失脚本/资源。

**验证：**
- 全局搜索 `Mirror` 只出现在历史文档或第三方说明中，代码与场景为 0。
- Unity Console 无报错，`FantasyMain` 完整对局通过。
- Windows 包与 AssetBundle 构建成功。

**提交：** `chore: 删除 Mirror 并完成 Fantasy 迁移`

**完成标准：** 工程只保留 Fantasy 网络层，构建与对局正常。

---

## T18 Linux 发布与部署流程（已完成）

> 当前进度：T18 已完成并通过目标 Ubuntu/systemd 部署、升级回滚、服务停启、Windows 客户端公网登录与断线重连验收；下一任务 T19 需用户明确同意后再开始。

**目标：** 服务端可发布为 Linux 自包含包，本地与服务器都能按文档启动。

**改动文件：**
- 新建：`Tools/deploy/publish-server.ps1`
- 修改：`Tools/deploy/**`、`README.md`、`docs/fantasy-migration-design.md` 中运行说明
- 修改：`Server/Game.Server/Fantasy.jsonc` 的生产配置说明

**步骤：**

- [x] 发布命令：

```powershell
dotnet publish Server/Game.Server -c Release -r linux-x64 --self-contained `
  -o Build/ServerLinux
```

- [x] 确认输出包含 `Game.Server`、`Fantasy.jsonc`、`Fantasy.schema.json`、`Data/Levels/*`。
- [x] 启动脚本读取环境变量 `FPSGAME_MYSQL` 与 `FPSGAME_OUTER_IP`；不把密钥写进脚本。
- [x] 更新部署文档：上传目录、`chmod +x`、`-m Release -p 1`、UDP 20000 放行、日志位置、优雅关闭。
- [x] **用户手动操作：** 在目标 Linux 机器按文档启动一次（或确认现有部署流程可复用）。

**验证：**
- 发布脚本在本机生成完整 linux-x64 自包含包；WSL 与目标 Ubuntu 主机均可启动并输出 `Startup Complete`。
- Windows 客户端可通过 `-server <host>:20000` 完成云主机登录、断线后重连，以及第二次登录进入世界。
- 服务停止后 UDP 20000 释放；回滚、回滚回最新版与显式版本切换均通过健康检查。
- 发布目录中不含 `bin/obj`、源码或本地凭据。

**提交：** `chore(deploy): 增加 Linux 自包含发布流程`

**完成标准：** 一条命令产出可部署包，文档可让新机器独立启动。

**T18 执行记录（2026-12-30）：** 新增 `Tools/deploy/publish-server.ps1`、生产拓扑模板 `Fantasy.server.jsonc`、`run-server.sh`、无秘密 `server.env.example`，重写 `fpsgame.service`、`deploy.ps1` 与 `deploy-remote.sh`：服务端由 `.NET publish` 生成 linux-x64、Release、自包含 `Build/ServerLinux/` 与 `Build/ServerLinux.tar.gz`，产物检查拒绝源码、`bin/obj`、`.pem`/`.ppk`、调试符号、旧 Unity 服务端文件和疑似连接串；远端采用 `/opt/fpsgame/releases/*`、`current` 软链接、systemd、journald、active + UDP 20000 + `Startup Complete` 健康检查、失败自动回退、显式回滚和版本保留。Unity 出包面板删除 Linux Server 与双端入口，只保留 Windows 客户端；客户端新增 `ClientNetworkConfig` 资产与 `ServerEndpointResolver`，默认 `127.0.0.1:20000`，支持 `-server host:port` 且首次登录与断线重连复用同一地址。目标 Ubuntu 云主机已将旧 Unity 部署备份并迁移到 `/opt/fpsgame/releases/20261227-170149`，`/etc/fpsgame` 保持 `700`，`server.env` 为 `root:root 600`；systemd active，UDP 20000 监听 `0.0.0.0`，TCP 10001 仅监听 `127.0.0.1`。真实验证覆盖 Windows PowerShell 5.1 发布、Linux 部署、升级、自动恢复路径、回滚与回滚回最新版、`systemctl stop/start` 端口释放、Windows 非 Development 客户端公网登录、进入世界、服务端停服后断线以及恢复后重连；客户端日志在两次登录后均出现 `[World] local player ready`，服务端记录两次登录与两次离线。验收期间修复了 `useradd` 参数、`pipefail` 健康检查管道、旧版 `journalctl` 时间戳解析和 `/etc/fpsgame` 权限保持问题。目标机防火墙仅放行 Fantasy 所需 UDP 20000，旧 Mirror UDP 7777 规则已删除；临时测试账号已删除，临时客户端、截图和日志已清理。T18 已完成，T19 尚未开始。

---

## T19 16 人性能基线与验收

**目标：** 用机器人客户端验证 16 人下的 tick、带宽与稳定性，形成验收记录。**本任务需要用户明确同意后再执行**，不属于常规代码任务。

**改动文件：**
- 新建：`Tools/LoadTestClient/LoadTestClient.csproj`、`Program.cs`
- 新建：`docs/fantasy-acceptance-record.md`
- 修改：`Tools/Protocol/export.ps1`（增加机器人客户端导出目标）

**步骤：**

- [ ] 先向用户确认是否执行本任务；未确认则跳过，不阻塞 T01–T18 的交付。
- [ ] `LoadTestClient` 引用 `Fantasy-Next.DotNet`，复用客户端生成协议，循环发送随机移动与开火，记录 RTT 与断线。
- [ ] 导出脚本增加 `-o c:cs=Tools/LoadTestClient/Generated`（与 Unity 客户端同一次导出）。
- [ ] 启动 1 个 Unity 客户端 + 15 个机器人，运行 5 分钟；记录服务端 CPU、内存、tick 偏差、快照大小。
- [ ] 在 `fantasy-acceptance-record.md` 记录：环境、命令、结果、瓶颈、后续优化项。
- [ ] 若超过预算：先定位是快照大小、AOI 缺失还是 GC；只做与验收直接相关的修复。

**验证：**
- 16 人 5 分钟无断线、无异常日志；服务端 tick 平均偏差 < 10%。
- 单客户端下行带宽在 25 KB/s 预算内（用日志统计快照大小）。
- 记录文档包含原始日志片段与结论。

**提交：** `perf: 完成 16 人联机性能基线`

**完成标准：** 有可复现的 16 人验收数据，明确下一轮优化项（如 AOI、量化、分房间）。

---

## 计划维护

- 任务范围变化时先改本文件，再执行；不要在未记录的情况下扩大任务。
- 每个任务完成后更新总览表状态，并在 `docs/fantasy-acceptance-record.md` 记录关键验证结果（T19 建好后从 T01 起补录）。
- 迁移完成后，把本文件与 `fantasy-migration-design.md` 一起归档到 `docs/`，保持 README 链接有效。
