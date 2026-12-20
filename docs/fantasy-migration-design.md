# Fantasy-Next 联机迁移方案

> 状态：方案评审稿，本文只描述目标与步骤，不包含代码改动。
> 适用工程：FPSGame-Y1（Unity `6000.3.6f1`）
> 目标框架：Fantasy-Next `1.0.5`

## 1. 目标与约束

| 项 | 约定 |
| --- | --- |
| 目录 | 仓库根目录拆成 `Client/` 与 `Server/` 两个平级目录，各自独立开发 |
| 服务端 | 纯 C# 控制台程序（`net10.0`），不引用 `UnityEngine`，可整体搬到其他项目 |
| 传输协议 | KCP（可靠 UDP），客户端与 Gate 之间使用 |
| 同步方式 | 服务端权威的状态同步（快照 + 客户端预测/插值） |
| 运行方式 | 服务端在本机启动控制台（本地服）；客户端可以是 Unity 编辑器 Play，也可以是打出来的包 |

本阶段不做的事：不改代码、不删 Mirror、不迁移业务逻辑。方案确认后再按第 10 节分阶段执行。

## 2. 版本与依赖

| 组件 | 版本 | 用途 |
| --- | --- | --- |
| `Fantasy-Next.Server`（NuGet） | `1.0.5` | 纯 C# 服务端框架 |
| `com.fantasy.next.unity`（OpenUPM） | `1.0.5` | Unity 客户端，含 KCP / TCP / WebSocket |
| `ProtocolExport` | `export-v1.0.3` | `.proto` 导出两端 C# 代码 |
| .NET SDK | `10.0+` | 服务端编译与运行 |
| `com.unity.nuget.newtonsoft-json` | `3.2.1` | Unity 包的依赖，装包时自动带入 |

框架要求 `.NET 10`，开发机需要先装 SDK；服务端最终以自包含方式发布，运行机器不需要装 .NET。

## 3. 目标目录结构

```text
FPSGame-Y1/
├─ Client/                          # Unity 工程根目录（Assets / Packages / ProjectSettings）
│  ├─ Assets/
│  │  ├─ Scripts/
│  │  │  ├─ Fantasy/                # 新客户端代码（asmdef：FPSGame.Client.Fantasy）
│  │  │  │  ├─ Net/                 # Session、输入采集、快照缓冲、预测校正
│  │  │  │  ├─ Generated/           # ProtocolExport 客户端输出，禁止手改
│  │  │  │  └─ Presentation/        # 角色表现、相机、动画、UI
│  │  │  └─ ...                     # 旧 Mirror 代码，T16/T17 再删除
│  │  └─ ...
│  ├─ Packages/
│  └─ ProjectSettings/
├─ Server/                          # 纯 C# 解决方案，Unity 不引用
│  ├─ FPSGame.Server.sln
│  ├─ Game.Server/                  # 控制台入口 + 业务
│  │  ├─ Game.Server.csproj
│  │  ├─ Program.cs
│  │  ├─ Fantasy.jsonc
│  │  ├─ Generated/                 # ProtocolExport 服务端输出，禁止手改
│  │  ├─ Scenes/                    # Gate / Game 场景逻辑
│  │  ├─ World/                     # 玩家、敌人、房间管理
│  │  ├─ Combat/                    # 命中判定、伤害结算
│  │  └─ Data/Levels/               # 从 Unity 导出的碰撞数据
├─ Shared/                          # 双端共享源码（见 3.2）
│  ├─ package.json                  # 作为 Unity 本地 UPM 包
│  └─ Runtime/                      # 纯 C#，无 UnityEngine
├─ Tools/
│  └─ Protocol/NetworkProtocol/     # 协议唯一来源（Outer / Inner / RoamingType.conf / .Cache）
├─ docs/
└─ README.md
```

说明：

- `Client/` 是原来的 Unity 工程整体平移，`Assets`、`Packages`、`ProjectSettings` 的相对关系不变。
- `Server/` 不放进 `Assets`，Unity 不会编译它，也不会被 AssetBundle 打包。
- 协议不放在任何一端，放在 `Tools/Protocol`，由导出工具同时写入两端。
- `Game.Shared` 与 `Shared/Runtime` 只放与引擎无关的代码（伤害公式、武器数值、状态结构、常量），不引用 `UnityEngine` 或 `Fantasy`。

### 3.1 目录重构步骤（一次性）

1. 关闭 Unity 编辑器，删除可重建目录：`Library/`、`Temp/`、`Logs/`、`obj/`、`Build/`、`AssetBundles/`、`ServerDemo/`、`ClientDemo/`。
2. 用 `git mv` 保留历史，不要用资源管理器剪切：
   - `Assets/`、`Packages/`、`ProjectSettings/` → `Client/` 下；
   - 根目录 `FPSGame-Y1.slnx` 及 Unity 生成的 `*.csproj` 不移动（已在忽略列表，Unity 会重新生成）；
   - `Tools/`、`docs/`、`README.md`、`AGENTS.md` 留在根目录。
3. 更新 `.gitignore` 中的路径：`/Library/` → `/Client/Library/`，`/Temp/` → `/Client/Temp/`，`/UserSettings/` → `/Client/UserSettings/`，`/Assets/OutsideAssets/` → `/Client/Assets/OutsideAssets/`；新增 `/Server/**/bin/`、`/Server/**/obj/`。
4. Unity Hub 重新添加工程，路径选 `Client/`；确认场景、预制体、AssetBundle 构建正常。
5. 检查并修正写死旧路径的脚本与文档：`Tools/deploy/`、`README.md`、`docs/`、构建菜单脚本。用全局搜索 `Assets/`、`ServerDemo`、`ClientDemo` 定位。
6. 重构单独一个提交，先保证"只搬家、功能不变"，再开始接 Fantasy。

风险：Unity 的 `Library/` 与部分绝对路径会失效，首次打开需要完整重导入；`git mv` 必须连同 `.meta` 一起移动。

### 3.2 双端共享代码

`Shared/` 同时服务两端：

- Unity 端在 `Client/Packages/manifest.json` 里加本地包：`"com.fpsgame.shared": "file:../../Shared"`；
- 服务端 `Game.Server.csproj` 用 `<Compile Include="../../Shared/Runtime/**/*.cs" LinkBase="Shared" />` 直接编译同一份源码；
- 约束：共享代码只能用 `System.Numerics` 等 BCL 类型，不能出现 `UnityEngine`、`Fantasy` 或平台相关 API。

如果不想引入本地 UPM 包，退化方案是共享代码只放协议和数值表，由导出工具/构建脚本复制到两端，但会有版本漂移风险，不推荐。

## 4. 服务端：纯 C# 控制台

### 4.1 工程组成

```text
Server/
├─ FPSGame.Server.sln
├─ Game.Server/            # Exe，入口 + Scene + 业务 + 生成的协议
├─ Game.Shared/            # 可选：把共享代码包成类库，供服务端其他项目引用
└─ Game.Server.Tests/      # 可选：纯 C# 单测，验证伤害/移动公式
```

`Game.Server.csproj` 关键配置：`net10.0`、`Exe`、`ImplicitUsings=enable`、`Nullable` 按团队习惯、引用 `Fantasy-Next.Server`。程序集名保持 `Game.Server`，生成的初始化类就是 `Game_Server_AssemblyInitializer`。

### 4.2 入口与启动

```csharp
using Fantasy.Generated;

await new Game_Server_AssemblyInitializer().Initialize();
Fantasy.Host.Run(args);
```

本地开发：

```powershell
cd Server
dotnet run --project Game.Server
```

看到 `Startup Complete` 后，Gate/Game 已经在监听。`Ctrl+C` 正常关闭。配置读取的是输出目录里的 `Fantasy.jsonc`，改完配置要重新构建。

发布自包含控制台：

```powershell
dotnet publish Server/Game.Server -c Release -r win-x64 --self-contained -o Build/Server
# Linux 服务器
dotnet publish Server/Game.Server -c Release -r linux-x64 --self-contained -o Build/ServerLinux
```

### 4.3 本地服配置（KCP）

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

要点：

- 只有写了 `outer` 的 Scene 对客户端开放；`innerPort` 固定走 TCP，只用于服务器进程之间。
- 第一阶段只开一个 `Game` Scene，登录、匹配、战斗全在里面，避免过早引入 Gate/Map/漫游的路由复杂度。人数上来或多地图时再拆（见 10.4）。
- 局域网联调时：`outerBindIP` 改 `0.0.0.0`，`outerIP` 改本机局域网 IP，客户端填该 IP；Windows 防火墙放行 UDP 20000。
- KCP 是可靠有序传输，不需要自己处理乱序和重传；但快照仍然要带 tick，客户端丢弃过期快照。

### 4.4 日志与运维

- 用框架 `Log`，不要 `Console.WriteLine` 混用，方便以后接文件/等级。
- 本地服保留 `-m Develop` 默认模式；部署时用 `-m Release -p 1` 单进程启动。
- 账号、数据库连接串走环境变量，不写进仓库（沿用现有 `Tools/deploy` 的做法）。

## 5. 客户端：Unity 编辑器或出包

### 5.1 安装与程序集

1. `Client/Packages/manifest.json` 添加 OpenUPM 注册表（`https://package.openupm.com`，scope `com.fantasy.next.unity`），安装 `com.fantasy.next.unity@1.0.5`。
2. 新建 asmdef，避免继续全部塞在 `Assembly-CSharp`：

| 程序集 | 位置 | 引用 | 是否注册 Fantasy |
| --- | --- | --- | --- |
| `FPSGame.Net` | `Client/Assets/Scripts/Net` | `Fantasy-Next.Unity`、`FPSGame.Shared` | 是 |
| `FPSGame.Generated` | `Client/Assets/Scripts/Generated` | `Fantasy-Next.Unity` | 是 |
| `FPSGame.GamePlay` | `Client/Assets/Scripts/GamePlay` | `FPSGame.Net`、`FPSGame.Generated`、`FPSGame.Shared` | 否 |
| `FPSGame.Editor` | `Client/Assets/Editor` | 上述 + UnityEditor | 否 |

3. 菜单 **Fantasy → 程序集注册** 打开两个程序集开关，提交生成的文件：`Client/Assets/Fantasy/Resources/FantasySettings.asset`、`Assets/Fantasy/link.xml`、对应目录的 `csc.rsp`。
4. 保留 Mirror 资源但不要启动 `NetworkManager`；Mirror 在 P4 阶段整体移除。

### 5.2 客户端启动

```csharp
Client.Start(); // 运行期只调用一次，内部创建 DontDestroyOnLoad 的 [Fantasy] 对象
var session = await Session.Connect("127.0.0.1:20000", NetworkProtocolType.KCP);
```

所有调用、回调和消息处理器都在 Unity 主线程，可以直接操作 GameObject。

### 5.3 地址配置与两种运行形态

新增 `ClientNetworkConfig`（ScriptableObject）：`Host`、`Port`、`Protocol`。

| 运行形态 | 服务端 | 客户端 | 默认地址 |
| --- | --- | --- | --- |
| 日常开发 | `dotnet run` 控制台 | Unity 编辑器 Play | `127.0.0.1:20000` |
| 出包自测 | 控制台 | Windows 包 | 同上 |
| 局域网联调 | 控制台（`0.0.0.0`） | 编辑器或包 | 服务器局域网 IP:20000 |
| 后续部署 | Linux 发布包 | 包 | 公网/内网域名，UDP 端口放行 |

出包时地址跟随 ScriptableObject；QA 可用命令行参数覆盖（例如 `-server 192.168.1.10:20000`），避免每次改资源重新出包。

## 6. 协议与导出

### 6.1 协议目录

```text
Tools/Protocol/NetworkProtocol/
├─ Outer/                 # 客户端 ↔ 服务器（ProtoBuf）
│  ├─ Login.proto
│  ├─ Gameplay.proto
│  └─ Outer.Cache         # 必须提交，保证 OpCode 稳定
├─ Inner/                 # 服务器 ↔ 服务器（MemoryPack），先建空目录
│  └─ Inner.Cache
└─ RoamingType.conf       # 不用漫游时写 []
```

命名沿用 `发送方2接收方_功能`：`C2G_`、`G2C_`，推给客户端的消息以 `*2C_` 开头。文件顶部 `option (NetworkProtocol) = "Game";` 指定归属 Scene。

### 6.2 首批协议

```protobuf
// Outer/Login.proto
option (NetworkProtocol) = "Game";

message C2G_LoginRequest // IRequest,G2C_LoginResponse
{
	string Account = 1;
	string Password = 2;
}

message G2C_LoginResponse // IResponse
{
	int64 PlayerId = 1;
}

// Outer/Gameplay.proto
option (NetworkProtocol) = "Game";

message C2G_PlayerInput // IMessage
{
	uint32 InputTick = 1;
	float MoveX = 2;
	float MoveZ = 3;
	float Yaw = 4;
	float Pitch = 5;
	uint32 Buttons = 6;      // 跳跃/蹲伏/开火等位标记
}

message G2C_Snapshot // IMessage
{
	uint32 ServerTick = 1;
	uint32 LastAckInput = 2; // 已处理到的最新输入序号，用于客户端校正
	repeated PlayerSnapshot Players = 3;
	repeated EnemySnapshot Enemies = 4;
}

message C2G_FireRequest // IRequest,G2C_FireResponse
{
	uint32 ClientTick = 1;
	float OriginX = 2;
	float OriginY = 3;
	float OriginZ = 4;
	float DirX = 5;
	float DirY = 6;
	float DirZ = 7;
}

message G2C_FireResponse // IResponse
{
	uint32 Hit = 1;
	int64 TargetId = 2;
	float HitX = 3;
	float HitY = 4;
	float HitZ = 5;
}
```

输入用单向 `IMessage`（每帧发，不需要回包），开火用 `IRequest`（需要确认结果）。协议细节在 P1 前再定稿。

### 6.3 导出

```powershell
dotnet run --project Tools/ProtocolExport/ProtocolExport -- `
  -p Tools/Protocol/NetworkProtocol `
  -o c:cs=Client/Assets/Scripts/Generated `
  -o s:cs=Server/Game.Server/Generated
```

- 每次导出覆盖生成文件，禁止手改；需要扩展就写 `partial class`。
- `Outer.Cache` / `Inner.Cache` 与 `.proto` 一起提交；改协议接口类型时先删缓存条目再导出，两端同时更新。
- 建议把导出命令写进 `Tools/Protocol/export.ps1`，并在 CI / 提交前检查生成结果是否一致。

## 7. 状态同步设计

### 7.1 权威与频率

| 项 | 取值 | 说明 |
| --- | --- | --- |
| 服务端逻辑 tick | 30 Hz | 固定步长，移动、AI、命中都在 tick 内结算 |
| 快照频率 | 15–20 Hz | 先 20 Hz，观察带宽后再降 |
| 客户端输入 | 30 Hz | 带序号，服务端按序应用 |
| 本地预测 | 每帧 | 只预测自己的移动，不做全局预测 |
| 远端插值 | 100–150 ms 缓冲 | 丢一两个快照不卡顿 |
| 位置量化 | 厘米 | 角度 16 位，血量/状态用整型 |

### 7.2 客户端校正

1. 客户端保存"已发送、未确认"的输入队列。
2. 收到快照后，用 `LastAckInput` 丢弃已确认输入，把角色拉回服务端位置。
3. 用剩余输入重新模拟，追上当前帧；误差小于阈值时平滑过渡，避免拉扯。
4. 远端玩家只做插值，不预测；超过 300 ms 没有新快照时冻结，不要外推。

### 7.3 带宽估算

单个玩家快照约 24 字节（Id 8 + 位置 6 + 朝向 2 + 状态 8）：

```text
带宽 ≈ 玩家数 × 24 B × 20 Hz
16 人 ≈ 7.7 KB/s / 客户端
```

加上敌人、事件和协议头，按 15–25 KB/s 预留。超过就做 AOI、降低远端频率或差分字段。

### 7.4 AOI（兴趣范围）

- 按房间/区块或距离（如 120 m）筛选可见实体，只发视野内的玩家和敌人。
- 第一版全量广播，客户端用快照差集创建/销毁视图；做 AOI 时再增加 `G2C_EntitySpawn` / `G2C_EntityDespawn` 显式通知。
- 第一版玩家数上限控制在 8–16 人。

### 7.5 射击与命中

- 客户端只发"开火意图"（起点、方向、tick），不直接结算伤害。
- 服务端校验：武器冷却、弹药、射击间隔、射线是否从合法位置发出，再做简化碰撞射线检测。
- 命中结果通过响应或独立事件广播；客户端播放效果，不修改血量。
- 后续可选：保存 200 ms 位置历史，做延迟补偿（lag compensation）；第一版不做。

## 8. 服务端简化碰撞（纯 C#）

### 8.1 关卡数据导出

新增 Unity Editor 工具（`Client/Assets/Editor/LevelCollisionExporter.cs`）：

- 遍历场景中的 `BoxCollider` / `CapsuleCollider`（可扩展到凸包），导出中心、尺寸、旋转到 JSON；
- 同时导出出生点、敌人刷新点、AI 路径点；
- 同时写入 `Client/Assets/StreamingAssets/Levels/<scene>.json` 与 `Server/Game.Server/Data/Levels/<scene>.json`，生成结果提交版本库，保证两端使用同一份关卡数据。

### 8.2 服务端移动

- 30 Hz 固定步长：输入 → 加速度/摩擦 → 重力 → 胶囊体扫掠碰撞 → 台阶处理。
- 碰撞用"胶囊 vs AABB/OBB"的扫掠检测，先做轴分离，再处理斜面和台阶；不做完整物理引擎。
- 服务端只维护位置、朝向、状态，不加载模型和动画。
- `UnityEngine.Vector3` 换成 `System.Numerics.Vector3`，共享数学工具放在 `Shared/`。

### 8.3 AI 与敌人

- 第一版用路径点 + 简单状态机（巡逻/追击/攻击），不引入 NavMesh。
- 敌人移动、开火、死亡全部在服务端 tick 内完成，客户端只收快照。
- 需要更复杂寻路时，再由 Unity 烘焙导航数据导出为服务端可读的图结构。

### 8.4 一致性取舍

服务端碰撞是简化的，和 Unity 客户端物理会有差异。原则：**以服务端结果为准**，客户端表现做插值和贴地修正；不要试图让两端物理完全一致。

## 9. Mirror → Fantasy 映射

| Mirror 现有实现 | Fantasy-Next 替代 |
| --- | --- |
| `NetworkManager` / HUD | 控制台 `Host.Run`；客户端 `Client.Start` + `Session.Connect` |
| `NetworkBehaviour` + `SyncVar` | 服务端状态对象 + 协议快照消息 |
| `Command` | `IRequest`（需要结果）或 `IMessage`（高频输入） |
| `ClientRpc` / `TargetRpc` | `session.Send(...)` / `Terminus.SendToClient` |
| `NetworkTransform` | `G2C_Snapshot` + 客户端插值/预测 |
| `NetworkAnimator` | 快照里的动画状态字段，客户端播放 |
| `OnServerAddPlayer` | Scene 内生成玩家实体，写入快照并广播 |
| `AccountAuthenticator` | Gate/Game 的 `C2G_LoginRequest` 处理器 + Session 组件 |
| `EncryptionTransport` + `KcpTransport` | Fantasy 内置 KCP；加密能力需单独确认（见 11 节） |
| 场景物体上的服务端脚本 | `Server/` 纯 C# 的 World/Combat 模块 |

## 10. 分阶段落地

### P0 目录重构与环境

- 产出：`Client/`、`Server/` 骨架，Unity 正常打开，`dotnet run` 能启动一个空服务端。
- 验收：编辑器 Play 无报错；AssetBundle 构建正常；控制台打印 `Startup Complete`。
- 不改任何联机逻辑。

### P1 连接打通

- 产出：登录协议 + 一个 `Game` Scene；Unity 编辑器与出包都能用 KCP 连上本地服，断线有提示。
- 验收：控制台能看到连接与登录日志；客户端断开/重连不崩；两端使用同一次导出的协议。

### P2 单玩家移动同步

- 产出：服务端 30 Hz 移动 + 简化碰撞；客户端输入上报、本地预测、快照校正。
- 验收：编辑器与包内角色移动一致；撞墙不穿模；网络延迟 100 ms 下手感可接受。

### P3 多人、战斗与表现

- 产出：多玩家快照、远端插值、动画状态、开火校验、血量与死亡；AOI 可先全量。
- 验收：2–4 个客户端同时在线，位置/朝向/动画一致；命中以服务端为准；带宽在预算内。

### P4 业务迁移与移除 Mirror

- 产出：账号/MySQL 登录、玩家生成、敌人 AI、武器数值迁入服务端；删除 Mirror 与 `NetworkBehaviour` 相关代码和资源。
- 验收：完整一局流程可跑通；不再依赖 Mirror；`Client/Assets/Mirror` 可安全删除。

### P5 部署与压测

- 产出：Linux 自包含发布、启动脚本、连接串环境变量；可选机器人压测。
- 验收：目标人数下 tick 稳定、无内存增长；断线重连与优雅关闭正常。

## 11. 风险与待确认

| 风险 | 影响 | 处理 |
| --- | --- | --- |
| 服务端碰撞与 Unity 物理存在差异 | 视觉穿墙/卡位 | 以服务端为准，客户端贴地修正；关卡导出时留碰撞余量 |
| Unity 6 与包声明版本不完全一致 | 编译/IL2CPP 问题 | P0 阶段先做空工程验证，再迁业务 |
| KCP 加密能力未确认 | 现有加密传输丢失 | 先确认官方能力；需要时在应用层做敏感字段保护，或评估 VPN/专线 |
| 协议与生成代码不同步 | 收不到消息、断连 | `.Cache` 提交、导出脚本化、CI 校验 |
| 目录重构破坏路径与历史 | 构建失败、丢引用 | `git mv` 保留 `.meta`；单独提交；先验证再动代码 |
| 带宽超预算 | 卡顿、丢包 | 20 Hz 快照 + 量化 + AOI；先限制人数 |
| 团队机器缺 .NET 10 | 服务端无法编译 | 统一 SDK 版本；发布自包含包规避 |

### 待确认

1. 目标同时在线人数与地图规模（决定是否第一版就做 AOI/分区）。
2. 是否需要跳跃、蹲伏、载具、攀爬（影响碰撞与移动复杂度）。
3. 现有账号体系是否原样保留 MySQL，还是改用 Fantasy 的 MongoDB 方案。
4. 是否需要保留传输加密；若需要，确认 Fantasy KCP 的加密支持。
5. 是否接受"第一阶段单 Scene"，还是一开始就拆 Gate + Map + 漫游。

## 12. 下一步

具体任务拆分见 [Fantasy-Next 迁移实施计划](fantasy-migration-plan.md)，按任务逐个执行。

1. 评审本方案，确认第 11 节的待确认项。
2. 执行 P0 目录重构（单独提交，不改逻辑）。
3. 搭服务端空工程 + 协议目录 + Unity 包接入，跑通 P1 连接。
4. 再按 P2–P5 逐阶段迁移，每阶段保留可回滚提交。
