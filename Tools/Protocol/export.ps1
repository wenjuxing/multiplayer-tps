# 一次导出协议到客户端与服务端，保证两端使用同一份生成代码
$ErrorActionPreference = "Stop"
$root = Resolve-Path (Join-Path $PSScriptRoot "..\..")
Push-Location $root
try {
    # 使用仓库内固定的 export-v1.0.3 导出器，避免本机版本差异
    ./Tools/ProtocolExport/ProtocolExport.exe `
      -p Tools/Protocol/NetworkProtocol `
      -o c:cs=Client/Assets/Scripts/Fantasy/Generated `
      -o s:cs=Server/Game.Server/Generated
    # 导出器返回非零时立即失败，不提交半套生成结果
    if ($LASTEXITCODE -ne 0) { throw "ProtocolExport failed: $LASTEXITCODE" }
} finally {
    Pop-Location
}
