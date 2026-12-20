# Tools/deploy —— 服务端一键发布

把 Unity 构建出来的 Linux Dedicated Server 包发布到腾讯云轻量服务器，并在服务器上做
**版本目录 + 软链切换**，因此回滚不需要重新上传。

Unity 的 `Tools > FPSGame-Y1` 菜单调用编辑器构建工具，服务端产物目录供 `deploy.ps1` 使用。 [Unity 出包与发布流程](../../docs/Skills/build-and-release.md)

## 文件

| 文件 | 说明 |
|---|---|
| `deploy.ps1` | **在 Windows 上运行**。打包 → 上传 → 远端部署 → 健康检查 |
| `deploy-remote.sh` | 远端执行体（由 `deploy.ps1` 自动上传；也可在服务器上手动跑） |
| `fpsgame.service` | systemd 单元模板，配合 `-InstallService` 安装 |

## 服务器目录约定

```
/opt/fpsgame                   软链，永远指向当前版本（systemd 用这个路径）
/opt/fpsgame-20261003-1530     每个版本一个独立目录
/opt/fpsgame-manual-...        首次部署时，原有的真实目录会被自动迁移成版本目录
/var/log/fpsgame/server.log    服务端日志
```

## 用法

```powershell
# 0) 先在 Unity 出包：菜单 Tools -> FPSGame-Y1 -> 打包服务端 (Linux Server)
#    （面板快捷键 Ctrl+Shift+B；会在出包前自动检查残留进程，并自动补设 Server 子目标）
#    输出固定在 Client\Build\LinuxServer，不需要手选目录

# 1) 首次：安装 systemd 单元并发布
.\Tools\deploy\deploy.ps1 -InstallService

# 2) 以后每次发布
.\Tools\deploy\deploy.ps1

# 3) 出事回滚到上一个版本（秒级，不用重新上传）
.\Tools\deploy\deploy.ps1 -Rollback
```

> 出包前想确认客户端要连哪台服务器：看 Unity 面板「① 服务端地址」，
> 本地 `127.0.0.1` / 真实 `43.142.103.57` 一键切换。切完记得 **Ctrl+S 保存场景**。
> 不想重新出包就换地址，用启动参数 `-serverAddr <ip>`（见 docs/Skills/build-and-release.md 第 2.3 节）。

常用参数：

| 参数 | 默认值 | 说明 |
|---|---|---|
| `-Server` | `43.142.103.57` | 服务器公网 IP |
| `-User` | `ubuntu` | 登录用户（需免密 sudo） |
| `-KeyPath` | `%USERPROFILE%\.ssh\G1.pem` | SSH 私钥 |
| `-BuildDir` | `<repo>\Client\Build\LinuxServer` | 构建产物目录 |
| `-ExeName` | `FPSGame-Y1.x86_64` | 可执行文件名，找不到会自动识别 `*.x86_64` |
| `-Keep` | `5` | 服务器上保留的历史版本数 |
| `-WithDebugSymbols` | 关 | 默认排除 `*_s.debug` / `*.pdb`，可让包小一半 |
| `-InstallService` | 关 | 顺带安装/更新 `fpsgame.service` |
| `-Rollback` | 关 | 回滚到上一个版本 |
| `-SkipHealthCheck` | 关 | 跳过发布后的状态/端口/日志检查 |

## 前提

- Windows 启用 OpenSSH 客户端（`ssh`/`scp`）与系统自带 `tar`
- 服务器上 `ubuntu` 用户可免密 `sudo`（腾讯云镜像默认满足）
- 腾讯云控制台防火墙已放行 **UDP 7777**

## 账号登录配置

服务端启动时会读取以下配置；缺失时服务端仍会运行，但登录返回“服务暂不可用”。

### 数据库连接串

- 新 .NET 服务端（`Server/Game.Server`）只读取环境变量 `FPSGAME_MYSQL`，不读取其他变量或本地文件；变量缺失或为空白时服务端仍启动，但登录返回 `ErrorCode = 5`（服务暂不可用），启动日志只记录来源或缺失状态，不输出连接串。
- 线上使用 `/etc/fpsgame/db.env`，由 systemd 的 `EnvironmentFile` 读取；文件权限建议 `600`，不要提交到仓库，也不要写进 Unity 场景或 AssetBundle。
- 文件内容示例（按实际数据库账号替换；线上 LighthouseDB 填实例概要页的内网地址）：

  ```bash
  FPSGAME_MYSQL=Server=<数据库内网地址>;Port=3306;Database=tpsgame;User ID=tpsgame_app;Password=替换为实际密码;
  ```

- 首次接入新数据库时，先执行 `Tools/deploy/sql/init-lighthouse-db.sql` 创建 `tpsgame` 库、`tpsgame_app` 账号和 `player_account` 表。

- 本地开发可在启动服务端前设置 `FPSGAME_MYSQL`（例如 PowerShell：`$env:FPSGAME_MYSQL = "Server=127.0.0.1;Port=3306;Database=tpsgame;User ID=tpsgame_app;Password=替换为实际密码;"`），不要把真实连接串写入仓库或日志。
- 本地 Windows 也可以双击仓库根目录的 `server.bat` 启动 .NET 服务端，脚本使用当前用户环境变量中的 `FPSGAME_MYSQL` 并自动编译运行 `Server/Game.Server`。
- 旧 Unity 服务端（Mirror 流程，T17/T18 前保留）仍读取 `FPSGAME_DB_CONNECTION`，本地也可写入 `Application.persistentDataPath/db_connection.txt`（可用 `FPSGAME_DB_CONNECTION_FILE` 指向其他文件）；两种变量名不要混用。
- `/etc/fpsgame` 目录建议权限 `700`，只允许服务运行用户与管理员访问。

### 加密密钥

- 服务端密钥文件固定为 `/etc/fpsgame/server-keys.json`。首次可用 Unity 的 `EncryptionTransport` inspector 的 Generate Key Pair 生成，或执行 `Tools > FPSGame-Y1 > Set Up Player Authentication`。
- 文件权限建议 `600`，属主为运行服务的用户（默认 `game`）。不要放在 `/opt/fpsgame` 软链指向的版本目录内，发布时会被替换。
- 客户端信任列表使用同一份公钥指纹；轮换密钥后必须重新出客户端，指纹不匹配的客户端会中止连接，不发送账号凭据。

## 服务端常用命令（SSH 上去之后）

```bash
systemctl status fpsgame --no-pager     # 状态
sudo systemctl restart fpsgame          # 重启
tail -f /var/log/fpsgame/server.log     # 实时日志
ss -lunp | grep 7777                    # 确认监听
ls -1dt /opt/fpsgame-*                  # 看所有版本
```

## 注意

- 构建产物目录不要放进 `Client/Assets/`，否则 Unity 会去导入这些文件
- 重新构建客户端/服务端前先关掉正在运行的旧进程，否则会报 “文件正在被使用”
- `*.pem` 私钥已在根 `.gitignore` 中排除，不要提交
