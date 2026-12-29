#Requires -Version 5.1
<#
.SYNOPSIS
    上传并部署或回滚 Linux Fantasy-Next 服务端。

.DESCRIPTION
    目标服务器、登录用户和 SSH 密钥必须显式传入。脚本默认上传
    Build/ServerLinux.tar.gz，并调用远端 deploy-remote.sh 执行版本切换。

.EXAMPLE
    .\deploy.ps1 -Server game.example.com -User ubuntu -KeyPath C:\keys\game.pem -InstallService
    .\deploy.ps1 -Server game.example.com -User ubuntu -KeyPath C:\keys\game.pem -Rollback
#>
[CmdletBinding()]
param(
    [string] $Server = "",
    [string] $User = "",
    [string] $KeyPath = "",
    [string] $PackagePath = "",
    [int] $Keep = 5,
    [switch] $InstallService,
    [switch] $Rollback,
    [string] $Version = ""
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

# 校验外部输入，避免把空值或 shell 特殊字符拼入远端命令。
if ([string]::IsNullOrWhiteSpace($Server)) {
    throw "必须显式提供 -Server。"
}
if ($Server -notmatch '^[A-Za-z0-9._-]+$') {
    throw "-Server 只允许主机名、IPv4 地址或合法主机字符。"
}
if ([string]::IsNullOrWhiteSpace($User)) {
    throw "必须显式提供 -User。"
}
if ($User -notmatch '^[a-z_][a-z0-9_-]*$') {
    throw "-User 不是合法的 Linux 登录用户名。"
}
if ([string]::IsNullOrWhiteSpace($KeyPath)) {
    throw "必须显式提供 -KeyPath。"
}
if (-not (Test-Path -LiteralPath $KeyPath)) {
    throw "SSH 密钥文件不存在：$KeyPath"
}
if ($Keep -lt 0) {
    throw "-Keep 不能小于 0。"
}
if ($Rollback -and $InstallService) {
    throw "-Rollback 不能与 -InstallService 同时使用。"
}
if (-not $Rollback -and -not [string]::IsNullOrWhiteSpace($Version)) {
    throw "-Version 只能用于 -Rollback。"
}
if (-not [string]::IsNullOrWhiteSpace($Version) -and $Version -notmatch '^[A-Za-z0-9._-]+$') {
    throw "-Version 只允许单个版本目录名。"
}

# 检查本机 OpenSSH 客户端和远端脚本。
foreach ($command in @("ssh", "scp")) {
    if (-not (Get-Command $command -ErrorAction SilentlyContinue)) {
        throw "未找到本机命令：$command"
    }
}
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$remoteScriptLocal = Join-Path $PSScriptRoot "deploy-remote.sh"
$unitFileLocal = Join-Path $PSScriptRoot "fpsgame.service"
if (-not (Test-Path -LiteralPath $remoteScriptLocal)) {
    throw "缺少远端部署脚本：$remoteScriptLocal"
}
if ($InstallService -and -not (Test-Path -LiteralPath $unitFileLocal)) {
    throw "缺少 systemd 单元模板：$unitFileLocal"
}

# 部署模式检查发布包；回滚模式不要求本机存在新包。
if ([string]::IsNullOrWhiteSpace($PackagePath)) {
    $PackagePath = Join-Path $repoRoot "Build\ServerLinux.tar.gz"
}
if (-not $Rollback -and -not (Test-Path -LiteralPath $PackagePath)) {
    throw "发布包不存在：$PackagePath；请先运行 Tools\deploy\publish-server.ps1。"
}

# 组装 SSH 连接参数和带时间戳的远端临时文件路径。
$target = "$User@$Server"
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$remoteScript = "/tmp/fpsgame-deploy-$stamp.sh"
$remoteCleanScript = "/tmp/fpsgame-deploy-$stamp.clean.sh"
$remotePackage = "/tmp/fpsgame-$stamp.tar.gz"
$remoteUnit = "/tmp/fpsgame-$stamp.service"
$sshOptions = @(
    "-i", $KeyPath,
    "-o", "BatchMode=yes",
    "-o", "ConnectTimeout=10",
    "-o", "StrictHostKeyChecking=accept-new"
)

# 执行远端命令并转发输出；失败是否抛错由调用方决定。
function Invoke-Remote {
    param(
        [Parameter(Mandatory = $true)]
        [string] $Command,
        [switch] $AllowFail
    )

    $output = & ssh @sshOptions $target $Command 2>&1
    $exitCode = $LASTEXITCODE
    if ($null -ne $output) {
        $output | ForEach-Object { Write-Host "    $_" }
    }
    if ($exitCode -ne 0 -and -not $AllowFail) {
        throw "远端命令失败，退出码：$exitCode"
    }
    return $exitCode
}

# 上传本地文件到远端固定路径，失败时立即终止。
function Send-RemoteFile {
    param(
        [Parameter(Mandatory = $true)]
        [string] $LocalPath,
        [Parameter(Mandatory = $true)]
        [string] $RemotePath
    )

    & scp @sshOptions $LocalPath "${target}:${RemotePath}"
    if ($LASTEXITCODE -ne 0) {
        throw "上传文件失败：$LocalPath"
    }
}

Write-Host "== 目标：$target ==" -ForegroundColor Cyan
$probeCode = Invoke-Remote "echo connected" -AllowFail
if ($probeCode -ne 0) {
    throw "无法连接 $target，请检查地址、用户名、密钥和网络。"
}

# 每次部署都上传当前远端脚本，避免服务器保留过期流程。
Write-Host "[deploy] 上传远端部署脚本"
Send-RemoteFile -LocalPath $remoteScriptLocal -RemotePath $remoteScript

$remoteArguments = @()
try {
    if ($Rollback) {
        $remoteArguments += "--rollback"
    } else {
        Write-Host "[deploy] 上传发布包 $PackagePath"
        Send-RemoteFile -LocalPath $PackagePath -RemotePath $remotePackage
        $remoteArguments += "--tar `"$remotePackage`""
    }

    if ($InstallService) {
        Write-Host "[deploy] 上传 systemd 单元模板"
        Send-RemoteFile -LocalPath $unitFileLocal -RemotePath $remoteUnit
        $remoteArguments += "--unit `"$remoteUnit`""
    }
    $remoteArguments += "--keep $Keep"
    if (-not [string]::IsNullOrWhiteSpace($Version)) {
        $remoteArguments += "--version `"$Version`""
    }

    # 转成 LF 后以 sudo 调用远端脚本；脚本自身执行健康检查和失败恢复。
    $argumentsText = $remoteArguments -join " "
    $runCommand = "tr -d '\r' < $remoteScript > $remoteCleanScript && " +
        "sudo -n bash $remoteCleanScript $argumentsText"
    Write-Host "[deploy] 执行远端版本操作"
    $remoteExitCode = Invoke-Remote $runCommand -AllowFail
} finally {
    # 无论成功失败都尝试清理临时上传文件，清理失败不覆盖主流程结果。
    $cleanupCommand = "rm -f $remoteScript $remoteCleanScript $remotePackage $remoteUnit"
    Invoke-Remote $cleanupCommand -AllowFail | Out-Null
}

if ($remoteExitCode -ne 0) {
    throw "远端部署或回滚失败，退出码：$remoteExitCode"
}

# 成功后显示当前服务、版本目录和 KCP 端口，便于人工复核。
Write-Host "[deploy] 远端状态"
$summaryCommand = "systemctl is-active fpsgame; " +
    "readlink -f /opt/fpsgame/current; " +
    "ss -lunp | grep ':20000' || true"
Invoke-Remote $summaryCommand -AllowFail | Out-Null

Write-Host "[deploy] 完成。" -ForegroundColor Green
