# DevicePoller 桌面端打包脚本（与 .github/workflows/release.yml 参数对齐）
# 用法示例：
#   .\scripts\publish.ps1                                           # 默认仅 win-x64（自包含单文件，JIT）
#   .\scripts\publish.ps1 -Version 0.2.0 -Zip                       # 指定版本号并打包为 zip
#   .\scripts\publish.ps1 -Aot -Version 0.2.0 -Zip                  # Native AOT（需本机原生工具链）
#   .\scripts\publish.ps1 -Runtimes win-x64,linux-x64,osx-arm64,osx-x64 -Version 0.2.0 -Zip
param(
    [string[]]$Runtimes = @("win-x64"),
    [string]$Configuration = "Release",
    [string]$Version = "",
    [switch]$Zip,
    [switch]$Aot
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot

if ($Aot) {
    # Native AOT 不支持跨系统编译：每个 RID 必须在与目标同系统的机器上构建
    $hostPrefix = if ($IsWindows) { "win-" } elseif ($IsMacOS) { "osx-" } else { "linux-" }
    foreach ($rid in $Runtimes) {
        if (-not $rid.StartsWith($hostPrefix, [StringComparison]::OrdinalIgnoreCase)) {
            Write-Error "Native AOT 不支持跨系统编译：当前系统无法构建 $rid，请在对应的操作系统上执行"
            exit 1
        }
    }

    # Windows 额外需要 VS「使用 C++ 的桌面开发」工作负载，提前给出可读提示而非 ILC 底层报错
    if ($IsWindows) {
        $vswhere = Join-Path ${env:ProgramFiles(x86)} "Microsoft Visual Studio/Installer/vswhere.exe"
        if (Test-Path $vswhere) {
            $vcPath = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
            if ([string]::IsNullOrWhiteSpace($vcPath)) {
                Write-Error "未检测到 Visual Studio C++ 工具链，无法进行 Native AOT 编译。请安装「使用 C++ 的桌面开发」工作负载（https://aka.ms/nativeaot-prerequisites），或不带 -Aot 使用自包含单文件发布"
                exit 1
            }
        }
    }
}

$extraArgs = if ($Aot) {
    # AOT 直接产出单个原生可执行文件，无需单文件打包与原生库自解压
    @("-p:PublishAot=true", "-p:StripSymbols=true", "-p:DebugType=none", "-p:DebugSymbols=false")
} else {
    @("-p:PublishSingleFile=true", "-p:IncludeNativeLibrariesForSelfExtract=true", "-p:DebugType=none", "-p:DebugSymbols=false")
}

if (-not [string]::IsNullOrWhiteSpace($Version)) {
    $cleanVersion = $Version.TrimStart('v', 'V')
    if ($cleanVersion -notmatch '^[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?$') {
        Write-Error "版本号格式无效：$Version（期望如 0.2.0 或 0.2.0-beta.1）"
        exit 1
    }

    $numericVersion = ($cleanVersion -split '-')[0]
    $extraArgs += "-p:Version=$cleanVersion"
    $extraArgs += "-p:AssemblyVersion=$numericVersion.0"
    $extraArgs += "-p:FileVersion=$numericVersion.0"
    $extraArgs += "-p:InformationalVersion=$cleanVersion"
}

foreach ($rid in $Runtimes) {
    $outDir = Join-Path $root "publish/$rid"
    $modeName = if ($Aot) { "Native AOT" } else { "自包含单文件" }
    Write-Host "publish $rid ($modeName) -> $outDir ..." -ForegroundColor Cyan

    $publishArgs = @(
        "publish",
        (Join-Path $root "DevicePoller.Desktop/DevicePoller.Desktop.csproj"),
        "-c", $Configuration,
        "-r", $rid,
        "-o", $outDir
    )

    # PublishAot 自身已隐含自包含，显式传入 --self-contained 仅用于非 AOT 的单文件发布
    if (-not $Aot) {
        $publishArgs += @("--self-contained", "true")
    }

    $publishArgs += $extraArgs

    & dotnet @publishArgs
    if ($LASTEXITCODE -ne 0) {
        Write-Error "publish $rid 失败"
        exit 1
    }

    # 清理原生库残留符号文件（与 CI 发布流程一致）
    Get-ChildItem -Path $outDir -Filter *.pdb -Recurse -ErrorAction SilentlyContinue | Remove-Item -Force

    if ($Zip) {
        $distDir = Join-Path $root "publish/dist"
        New-Item -ItemType Directory -Force -Path $distDir | Out-Null
        $verTag = if ([string]::IsNullOrWhiteSpace($Version)) { "local" } else { "v$($Version.TrimStart('v', 'V'))" }
        $zipPath = Join-Path $distDir "DevicePoller-$verTag-$rid.zip"
        Compress-Archive -Path (Join-Path $outDir "*") -DestinationPath $zipPath -Force
        Write-Host "已生成压缩包：$zipPath" -ForegroundColor Green
    }
}

Write-Host "完成：publish/ 目录" -ForegroundColor Green
