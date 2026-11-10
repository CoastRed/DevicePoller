# DevicePoller 自包含单文件打包脚本
# 用法示例：
#   .\scripts\publish.ps1                          # 默认仅 win-x64
#   .\scripts\publish.ps1 -Runtimes win-x64,linux-x64,osx-x64
param(
    [string[]]$Runtimes = @("win-x64"),
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot

foreach ($rid in $Runtimes) {
    Write-Host "publish $rid ..." -ForegroundColor Cyan
    dotnet publish (Join-Path $root "DevicePoller/DevicePoller.Desktop/DevicePoller.Desktop.csproj") `
        -c $Configuration -r $rid --self-contained true `
        -p:PublishSingleFile=true `
        -o (Join-Path $root "publish/$rid")
    if ($LASTEXITCODE -ne 0) {
        Write-Error "publish $rid 失败"
        exit 1
    }
}

Write-Host "完成：publish/ 目录" -ForegroundColor Green
