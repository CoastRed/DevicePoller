# DevicePoller Android 打包脚本（与 .github/workflows/release.yml 参数对齐）
# 用法示例：
#   .\scripts\publish-android.ps1                                   # 调试密钥签名的 APK（仅限本机安装验证，不能对外分发）
#   .\scripts\publish-android.ps1 -Aab                              # 同时产出 AAB 与由其生成的通用 APK
#   .\scripts\publish-android.ps1 -Version 0.2.5 -Aab -KeystorePath C:\keys\devicepoller-release.jks -KeystoreAlias devicepoller
#   正式签名需通过环境变量传入密码：ANDROID_KEYSTORE_PASSWORD（密钥库密码，必填）、ANDROID_KEY_PASSWORD（密钥密码，可选，默认同密钥库密码）
param(
    [string]$Configuration = "Release",
    [string]$Version = "",
    [switch]$Aab,
    [string]$KeystorePath = "",
    [string]$KeystoreAlias = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot

# 发布包 ABI 为 arm64 + armv7（真机）；开关让 csproj 选用发布 ABI，VS / 模拟器构建不带该开关以沿用含 x64 的 SDK 默认值
$extraArgs = @("-p:AndroidReleaseAbis=true")
if ($Aab) {
    # MSBuild 命令行会把 ; 当作多个属性的分隔符，列表里的分号需转义为 %3B
    $extraArgs += "-p:AndroidPackageFormat=aab", "-p:AndroidPackageFormats=aab%3Bapk"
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

$hasReleaseSigning = -not [string]::IsNullOrWhiteSpace($KeystorePath)
if ($hasReleaseSigning) {
    if (-not (Test-Path -LiteralPath $KeystorePath -PathType Leaf)) {
        Write-Error "未找到签名密钥库：$KeystorePath"
        exit 1
    }
    if ([string]::IsNullOrWhiteSpace($KeystoreAlias)) {
        Write-Error "指定 -KeystorePath 时必须同时指定 -KeystoreAlias"
        exit 1
    }
    if ([string]::IsNullOrEmpty($env:ANDROID_KEYSTORE_PASSWORD)) {
        Write-Error "正式签名需要先设置环境变量 ANDROID_KEYSTORE_PASSWORD（密钥库密码）"
        exit 1
    }

    # 密码经环境变量作为 MSBuild 属性传给 dotnet，不出现在命令行中
    $env:AndroidSigningStorePass = $env:ANDROID_KEYSTORE_PASSWORD
    $env:AndroidSigningKeyPass = if ([string]::IsNullOrEmpty($env:ANDROID_KEY_PASSWORD)) { $env:ANDROID_KEYSTORE_PASSWORD } else { $env:ANDROID_KEY_PASSWORD }
    $extraArgs += "-p:AndroidKeyStore=true"
    $extraArgs += "-p:AndroidSigningKeyStore=$(Resolve-Path -LiteralPath $KeystorePath | Select-Object -ExpandProperty Path)"
    $extraArgs += "-p:AndroidSigningKeyAlias=$KeystoreAlias"
}
elseif (-not [string]::IsNullOrWhiteSpace($KeystoreAlias)) {
    Write-Error "指定 -KeystoreAlias 时必须同时指定 -KeystorePath"
    exit 1
}

$outDir = Join-Path $root "publish/android"
$modeName = if ($hasReleaseSigning) { "正式签名" } else { "调试签名（仅限安装验证）" }
Write-Host "publish android ($modeName) -> $outDir ..." -ForegroundColor Cyan

try {
    & dotnet publish (Join-Path $root "DevicePoller.Android/DevicePoller.Android.csproj") -c $Configuration -o $outDir @extraArgs
    if ($LASTEXITCODE -ne 0) {
        Write-Error "publish android 失败"
        exit 1
    }
}
finally {
    # 密码只传给本次 dotnet 进程，无论成败都立即从当前会话清除
    Remove-Item Env:AndroidSigningStorePass, Env:AndroidSigningKeyPass -ErrorAction SilentlyContinue
}

Get-ChildItem -Path $outDir -Include *.apk, *.aab -Recurse | ForEach-Object { Write-Host "已生成：$($_.FullName)" -ForegroundColor Green }
if (-not $hasReleaseSigning) {
    Write-Warning "未指定 -KeystorePath，产物使用调试密钥签名，只能用于安装验证；对外分发请使用正式密钥库"
}
Write-Host "完成：publish/android 目录" -ForegroundColor Green