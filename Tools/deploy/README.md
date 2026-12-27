# Tools/deploy —— T18 前旧部署资产

> **状态：不可用于当前服务端。** T17 已完成旧网络发布流程清理；Fantasy-Next Linux 远端发布由 T18 单独建立。当前本地运行与出包流程见 [出包与发布流程](../../docs/Skills/build-and-release.md)。

`deploy.ps1`、`deploy-remote.sh` 与 `fpsgame.service` 是旧服务端发布流程的保留文件，只作为 T18 重写时的参考，不代表当前 `Server/Game.Server` 的部署方式。不要把其中的端口、目录、进程或密钥步骤用于当前 Fantasy-Next 服务端。

## 数据库初始化

首次接入新数据库时，执行 `Tools/deploy/sql/init-lighthouse-db.sql` 创建 `tpsgame` 库、`tpsgame_app` 账号和 `player_account` 表。

当前 .NET 服务端只读取环境变量 `FPSGAME_MYSQL`，不读取其他变量或本地文件；缺失或为空白时服务端仍启动，但登录返回 `ErrorCode = 5`（服务暂不可用）。启动日志只记录来源或缺失状态，不输出连接串。

本地 PowerShell 示例：

```powershell
$env:FPSGAME_MYSQL = "Server=127.0.0.1;Port=3306;Database=tpsgame;User ID=tpsgame_app;Password=替换为实际密码;"
.\server.bat
```

真实连接串只放在本机环境变量或未提交的部署环境中，不写入仓库、Unity 场景、AssetBundle 或日志。

## T18 待重写范围

- Fantasy-Next 服务端自包含发布与版本目录。
- Linux 服务管理、日志、健康检查与回滚。
- 客户端服务器地址配置。
- KCP 传输所需的防火墙与端口约定。
