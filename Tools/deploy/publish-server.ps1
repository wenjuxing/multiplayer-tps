#Requires -Version 5.1
<#
.SYNOPSIS
    发布 Linux x64 自包含 Fantasy-Next 服务端。

.DESCRIPTION
    清理 Build/ServerLinux，执行 Release 自包含发布，复制生产拓扑和部署模板，
    并生成 Build/ServerLinux.tar.gz。
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

# 定位仓库根目录与固定发布路径，避免依赖调用者的当前目录。
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$serverProject = Join-Path $repoRoot "Server\Game.Server\Game.Server.csproj"
$serverDataDir = Join-Path $repoRoot "Server\Game.Server\Data"
$serverSchema = Join-Path $repoRoot "Server\Game.Server\Fantasy.schema.json"
$productionConfig = Join-Path $PSScriptRoot "Fantasy.server.jsonc"
$publishDir = Join-Path $repoRoot "Build\ServerLinux"
$archivePath = Join-Path $repoRoot "Build\ServerLinux.tar.gz"

# 检查本脚本依赖的源码、配置和压缩工具。
foreach ($required in @($serverProject, $serverDataDir, $serverSchema, $productionConfig)) {
    if (-not (Test-Path -LiteralPath $required)) {
        throw "发布所需文件不存在：$required"
    }
}

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw "未找到 dotnet，无法发布服务端。"
}

if (-not (Get-Command tar -ErrorAction SilentlyContinue)) {
    throw "未找到 tar，无法生成 Linux 发布压缩包。"
}

# 每次发布都从空目录开始，避免旧运行库或旧配置文件混入产物。
$buildRoot = Join-Path $repoRoot "Build"
New-Item -ItemType Directory -Path $buildRoot -Force | Out-Null
if (Test-Path -LiteralPath $publishDir) {
    Remove-Item -LiteralPath $publishDir -Recurse -Force
}
if (Test-Path -LiteralPath $archivePath) {
    Remove-Item -LiteralPath $archivePath -Force
}

# 执行 Linux 自包含发布，并关闭调试符号以缩小部署包。
Write-Host "[deploy] 发布 linux-x64 Release 服务端到 $publishDir"
& dotnet publish $serverProject `
    -c Release `
    -r linux-x64 `
    --self-contained true `
    -o $publishDir `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    -p:CopyOutputSymbolsToPublishDirectory=false
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish 失败，退出码：$LASTEXITCODE"
}

# 用生产模板替换发布目录中的本地开发配置，并补齐运行时必需文件。
Copy-Item -LiteralPath $productionConfig -Destination (Join-Path $publishDir "Fantasy.jsonc") -Force
Copy-Item -LiteralPath $serverSchema -Destination (Join-Path $publishDir "Fantasy.schema.json") -Force
Copy-Item -LiteralPath $serverDataDir -Destination (Join-Path $publishDir "Data") -Recurse -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot "run-server.sh") -Destination $publishDir -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot "fpsgame.service") -Destination $publishDir -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot "server.env.example") -Destination $publishDir -Force

# 发布前拒绝源码、旧 Unity 服务端文件、密钥、调试符号和本机环境文件。
$forbiddenFileNames = @("server.env", "Multiplayer-TPS.x86_64", "UnityPlayer.so")
$forbiddenSuffixes = @(".cs", ".csproj", ".sln", ".slnx", ".pem", ".ppk", ".key", ".pdb")
$forbiddenDirectories = @("bin", "obj")
foreach ($file in Get-ChildItem -LiteralPath $publishDir -Recurse -File) {
    if ($forbiddenFileNames -contains $file.Name -or $forbiddenSuffixes -contains $file.Extension.ToLowerInvariant()) {
        throw "发布目录包含禁止文件：$($file.FullName)"
    }
}
foreach ($directory in Get-ChildItem -LiteralPath $publishDir -Recurse -Directory) {
    if ($forbiddenDirectories -contains $directory.Name -or $directory.Name -like "*_Data") {
        throw "发布目录包含禁止目录：$($directory.FullName)"
    }
}

# 生产配置必须保留环境变量占位符，且不能写入本地开发拓扑或连接串。
$publishedConfig = Get-Content -Raw -LiteralPath (Join-Path $publishDir "Fantasy.jsonc")
if ($publishedConfig -notmatch '\$\{FPSGAME_OUTER_IP\}') {
    throw '生产 Fantasy.jsonc 缺少 ${FPSGAME_OUTER_IP} 占位符。'
}
if ($publishedConfig -match '"outerIP"\s*:\s*"127\.0\.0\.1"' -or
    $publishedConfig -match '"outerBindIP"\s*:\s*"127\.0\.0\.1"') {
    throw "生产 Fantasy.jsonc 仍包含本地开发对外地址。"
}
if ($publishedConfig -match '(?i)\b(Password|Pwd)\s*=') {
    throw "生产 Fantasy.jsonc 包含疑似连接串密码。"
}

# 文本类发布文件不得包含已赋值的数据库密码字段。
$textExtensions = @(".json", ".jsonc", ".service", ".sh", ".example", ".txt", ".config")
foreach ($file in Get-ChildItem -LiteralPath $publishDir -Recurse -File |
        Where-Object { $textExtensions -contains $_.Extension.ToLowerInvariant() }) {
    $content = Get-Content -Raw -LiteralPath $file.FullName
    if ($content -match '(?i)\b(Password|Pwd)\s*=') {
        throw "发布文件包含疑似连接串密码：$($file.FullName)"
    }
}

# 生成保留目录结构的 gzip 压缩包，供 deploy.ps1 上传。
Write-Host "[deploy] 生成发布压缩包 $archivePath"
& tar -czf $archivePath -C $publishDir .
if ($LASTEXITCODE -ne 0) {
    throw "生成发布压缩包失败，退出码：$LASTEXITCODE"
}

# 再检查压缩包条目，确保禁止文件没有绕过目录检查进入归档。
Write-Host "[deploy] 检查发布压缩包内容"
$archiveEntries = & tar -tzf $archivePath
if ($LASTEXITCODE -ne 0) {
    throw "读取发布压缩包失败，退出码：$LASTEXITCODE"
}
foreach ($entry in $archiveEntries) {
    $normalized = $entry.Replace("\", "/")
    if ($normalized -match '(?i)(^|/)(bin|obj)/' -or
        $normalized -match '(?i)\.(cs|csproj|sln|slnx|pem|ppk|key|pdb)$' -or
        $normalized -match '(?i)/(Multiplayer-TPS\.x86_64|UnityPlayer\.so)$' -or
        $normalized -match '(?i)/server\.env$' -or
        $normalized -match '(?i)/[^/]+_Data/$') {
        throw "发布压缩包包含禁止条目：$entry"
    }
}

Write-Host "[deploy] 服务端发布完成：$publishDir"
Write-Host "[deploy] 部署压缩包：$archivePath"
