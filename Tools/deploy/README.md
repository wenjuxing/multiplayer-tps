# Tools/deploy —— Fantasy-Next 服务端发布与部署

本目录负责 `.NET 10` 服务端的 Linux 自包含发布、服务器启动与版本部署。Unity 出包面板只负责 Windows 客户端，不再生成 Unity Linux Server。

## 服务端发布

在仓库根目录运行：

```powershell
.\Tools\deploy\publish-server.ps1
```

脚本会清理旧发布目录，执行 `linux-x64`、Release、自包含 `dotnet publish`，并把生产配置和部署模板整理到 `Build/ServerLinux/`，最后生成 `Build/ServerLinux.tar.gz`。发布目录约定：

```text
Build/ServerLinux/
  Game.Server
  Game.Server.dll
  ...                         # linux-x64 自包含运行时
  Fantasy.jsonc               # 生产拓扑模板
  Fantasy.schema.json
  Data/Levels/FantasyArena.json
  run-server.sh
  fpsgame.service
  server.env.example
```

`Build/ServerLinux/` 与压缩包属于构建产物，不提交 Git。发布脚本会拒绝源码、`bin/obj`、`.pem`/`.ppk`、调试符号、旧 Unity 服务端文件和疑似连接串密码。

## 环境变量与凭据

生产配置模板 `Fantasy.server.jsonc` 使用 `${FPSGAME_OUTER_IP}` 占位符。真实值只放在目标机的 `/etc/fpsgame/server.env`，不要写入仓库、发布包或日志。可从 `server.env.example` 复制后替换占位值，并设置为仅管理员可读：

```bash
sudo install -d -m 755 /etc/fpsgame
sudo install -m 600 server.env.example /etc/fpsgame/server.env
sudoedit /etc/fpsgame/server.env
```

`FPSGAME_OUTER_IP` 是客户端访问服务器使用的地址；`FPSGAME_MYSQL` 是账号服务连接串。缺失 `FPSGAME_MYSQL` 时服务端仍可启动，但登录返回“服务暂不可用”。

## Linux 服务器目录

部署脚本使用固定目录，版本之间通过软链接切换：

```text
/opt/fpsgame/
  releases/
    20261227-153000/
    20261227-170000/
  current -> releases/20261227-170000
/etc/fpsgame/server.env
/etc/systemd/system/fpsgame.service
```

服务以专用 `fpsgame` 账号运行，读取 `/etc/fpsgame/server.env`，标准输出和错误进入 journald。发布目录保持 root 所有，服务只读取和执行，不把凭据放进版本目录。

## 首次 SSH 部署

目标机需要支持 systemd、`tar`、`ss`、`journalctl`，并允许部署用户免交互执行 `sudo`。自包含发布不要求预装 .NET SDK，但仍需要发行版的 ICU 等基础运行库；Debian/Ubuntu 可用 `apt-cache search '^libicu[0-9]'` 确认对应 `libicuXX` 包并安装。`/etc/fpsgame` 保持 `700`，环境文件保持 `600`。先在目标机创建受保护的环境文件：

```bash
sudo install -d -m 755 /etc/fpsgame
sudo tee /etc/fpsgame/server.env >/dev/null <<'EOF'
FPSGAME_OUTER_IP=<公网或客户端可达地址>
FPSGAME_MYSQL=<MySQL 连接串>
EOF
sudo chmod 600 /etc/fpsgame/server.env
```

在仓库根目录发布并首次安装服务：

```powershell
.\Tools\deploy\publish-server.ps1
.\Tools\deploy\deploy.ps1 `
  -Server <服务器地址> `
  -User <SSH 用户> `
  -KeyPath <SSH 私钥路径> `
  -InstallService
```

`deploy.ps1` 会上传 `Build/ServerLinux.tar.gz` 和 `deploy-remote.sh`，远端脚本解压到 `/opt/fpsgame/releases/<UTC 时间>`，切换 `current`，重启服务并检查 systemd active、UDP 20000 与 `Startup Complete`。任何一项失败都会自动恢复上一版本并返回非零退出码。

`-Server`、`-User`、`-KeyPath` 没有默认值，必须显式提供。服务账号和目录由远端脚本创建，首次部署前只需准备 `/etc/fpsgame/server.env`。

如果目标机仍沿用旧 Unity 部署并把 `/opt/fpsgame` 设为软链接或普通目录，应先在维护窗口停止旧服务并把旧 `/opt/fpsgame` 改名备份，确认新流程使用真实目录 `/opt/fpsgame/` 后再首次部署；远端脚本检测到 `/opt/fpsgame` 是软链接时会拒绝部署，不要在新旧目录布局并存时直接切换。

## 手动解包

不使用 `deploy.ps1` 时，可手动完成同等版本切换。将压缩包上传到目标机后执行：

```bash
release_id="$(date -u +%Y%m%d-%H%M%S)"
release_dir="/opt/fpsgame/releases/$release_id"
sudo install -d -m 755 "$release_dir"
sudo tar --no-same-owner -xzf /tmp/ServerLinux.tar.gz -C "$release_dir"
sudo sed -i 's/\r$//' \
  "$release_dir/run-server.sh" \
  "$release_dir/fpsgame.service" \
  "$release_dir/server.env.example"
sudo chmod 755 "$release_dir/Game.Server" "$release_dir/run-server.sh"
sudo ln -sfn "$release_dir" /opt/fpsgame/current
sudo tr -d '\r' < "$release_dir/fpsgame.service" > /etc/systemd/system/fpsgame.service
sudo chmod 644 /etc/systemd/system/fpsgame.service
sudo systemctl daemon-reload
sudo systemctl enable --now fpsgame
```

手动流程不会自动执行健康检查或失败恢复；正式升级优先使用 `deploy.ps1`。人工切换后仍应检查 `systemctl`、端口和日志。

## 防火墙与端口

客户端只通过 KCP 访问 UDP 20000。云安全组和主机防火墙仅放行该 UDP 端口：

```bash
sudo ufw allow 20000/udp
sudo ss -lunp | grep ':20000'
sudo ss -ltnp | grep ':10001'
```

预期结果是 UDP 20000 对外监听，TCP `innerPort` 10001 只绑定 `127.0.0.1`。不要为 TCP 10001 添加公网安全组或防火墙规则；从旧 Mirror 服务迁移时应删除原 UDP 7777 放行规则。

## Windows 客户端连接

Windows 包默认读取 `ClientNetworkConfig.asset` 中的本地地址 `127.0.0.1:20000`。连接部署服务器时在启动参数中覆盖，无需重新出包：

```powershell
.\FPSGame-Y1.exe -server <服务器地址>:20000
```

首次登录和断线重连复用同一个启动时解析出的地址。参数缺少主机、缺少端口或端口不在 `1..65535` 时，客户端记录警告并回退到配置资产默认值。

## 日志与服务管理

```bash
sudo systemctl status fpsgame
sudo journalctl -u fpsgame -f
sudo systemctl restart fpsgame
sudo systemctl stop fpsgame
sudo systemctl start fpsgame
```

正常停止应释放 UDP 20000；再次启动后日志重新出现 `Startup Complete`。服务日志只记录账号状态和数据来源，不输出 `FPSGAME_MYSQL` 内容。

## 升级与回滚

升级时先重新发布，再执行不带 `-InstallService` 的部署命令：

```powershell
.\Tools\deploy\publish-server.ps1
.\Tools\deploy\deploy.ps1 `
  -Server <服务器地址> `
  -User <SSH 用户> `
  -KeyPath <SSH 私钥路径>
```

回滚到上一版本：

```powershell
.\Tools\deploy\deploy.ps1 `
  -Server <服务器地址> `
  -User <SSH 用户> `
  -KeyPath <SSH 私钥路径> `
  -Rollback
```

回滚到指定版本目录：

```powershell
.\Tools\deploy\deploy.ps1 `
  -Server <服务器地址> `
  -User <SSH 用户> `
  -KeyPath <SSH 私钥路径> `
  -Rollback `
  -Version 20261227-153000
```

默认保留最近 5 个版本，可用 `-Keep <N>` 调整；`-Keep 0` 表示不自动清理。当前版本和用于回滚的上一版本不会被清理。

## 数据库初始化

首次接入新数据库时，执行 `Tools/deploy/sql/init-lighthouse-db.sql` 创建 `tpsgame` 库、`tpsgame_app` 账号和 `player_account` 表。

当前 .NET 服务端只读取环境变量 `FPSGAME_MYSQL`，不读取本地配置文件中的连接串；缺失或为空白时服务端仍启动，但登录返回 `ErrorCode = 5`（服务暂不可用）。启动日志只记录来源或缺失状态，不输出连接串。

本地 PowerShell 示例：

```powershell
$env:FPSGAME_MYSQL = "Server=127.0.0.1;Port=3306;Database=tpsgame;User ID=tpsgame_app;Password=替换为实际密码;"
.\server.bat
```

真实连接串只放在本机环境变量或未提交的部署环境中，不写入仓库、Unity 场景、AssetBundle 或日志。
