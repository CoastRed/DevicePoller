# 发布与 CI/CD

全部发布产物托管在**本仓库的 [Releases](https://github.com/CoastRed/DevicePoller/releases)**，由 Release 工作流用内置的 `GITHUB_TOKEN` 创建。程序内自动更新读取「最新版 Release」的匿名下载直链，因此**仓库必须公开**，私有仓库下匿名下载返回 404、自动更新不可用。本文说明两条 GitHub Actions 工作流的职责、版本号规则、各平台打包方式与所需 Secret。

## 1. 总览

| 工作流 | 触发方式 | 内容 |
|---|---|---|
| **CI**（`.github/workflows/build.yml`） | 推送 / PR 到 `main`（忽略 `docs/**`、`*.md`、`.gitignore`）、手动 | 桌面端 Release 构建 + `DevicePoller.Core.Tests` + Native AOT 兼容门禁（Ubuntu / Windows）；Android APK 打包（调试签名）；iOS 未签名发布；浏览器站点打包 |
| **Release**（`.github/workflows/release.yml`） | 推送 `v*.*.*` 标签、手动（填版本号 / 更新说明 / 是否公开） | 版本校验 + 测试门禁 → 桌面端 Native AOT + Velopack（`win-x64` / `linux-x64` / `osx-arm64` / `osx-x64`）；Android AAB + APK（正式签名）；iOS IPA（签名）；浏览器站点 zip → 合并上传到本仓库的同一个 Release |

Release 附件命名：

| 平台 | 文件 | 说明 |
|---|---|---|
| 桌面 | `DevicePoller-<版本>-<rid>-Setup.exe`、`-Portable.zip`、`.AppImage`、`.pkg` 等 | Velopack 产物，名称不变，客户端自动更新依赖它们 |
| Android | `DevicePoller-<版本>-android.apk` | 通用 APK（arm64-v8a + armeabi-v7a），可直接侧载 |
| Android | `DevicePoller-<版本>-android.aab` | 应用商店上传格式，与 APK 同一次构建产出 |
| iOS | `DevicePoller-<版本>-ios.ipa` | 已签名，用于 Ad Hoc / TestFlight 分发（取决于描述文件类型） |
| 浏览器 | `DevicePoller-<版本>-browser.zip` | WebAssembly 静态站点，解压到任意静态服务器即可访问 |

移动端签名是可选配置：未配置对应 Secret 时 Release 跳过该平台并给出提示，桌面端发布不受影响。

## 2. 版本号规则

- 唯一来源是仓库根目录 `Directory.Build.props` 的 `<Version>`；CI 与 Release 通过 `-p:Version` 覆盖，所有平台的程序集版本一致
- `NumericVersion` 由 `Version` 去掉预发布后缀得到（`0.2.4-beta.1` → `0.2.4`）
- Android：`versionName` 直接取 `Version`（允许带 `-beta.1`）；`versionCode` 必须是整数且逐版递增，按「主 × 10000 + 次 × 100 + 修订」拼接（`0.2.4` → `204`，`1.2.3` → `10203`）。预发布版与正式版共用同一值，Android 允许相同 `versionCode` 覆盖安装；需要时可 `-p:ApplicationVersion=` 覆盖
- iOS：`CFBundleShortVersionString` 与 `CFBundleVersion` 都取 `NumericVersion`（App Store 只接受纯数字）；同一短版本多次上传 TestFlight 时需传入更大的构建号 `-p:ApplicationVersion=`
- 手动触发 Release 时版本号来自输入框；标签触发时来自标签名，格式校验为 `X.Y.Z` 或 `X.Y.Z-预发布`

## 3. 桌面端

流程与原发布流程一致：四个 RID 分别在相同架构的原生 Runner 上完成 Native AOT 发布，`vpk pack` 打包并生成增量包，`vpk upload` 合并上传到本仓库的 Release。要点：

- `vpk` 工具版本（`release.yml` 的 `VELOPACK_VERSION`）必须与 `Directory.Packages.props` 中的 `Velopack` 包版本一致
- 本地验证：`scripts/publish.ps1`（命令行）或 VS 发布配置 `LocalVpkSetup`（发布后自动调用 vpk），详见 README「发布流程」

## 4. 移动端与浏览器端

### 4.1 Android

- 工程文件 `DevicePoller.Android/DevicePoller.Android.csproj` 固定 `AndroidPackageFormat=apk`，本地构建只产出 APK
- CI 作业每次运行都执行 `dotnet publish -c Release`，未配置密钥时 .NET SDK 自动生成调试密钥签名，产物作为 `android-apk` 附件供安装验证，**不能对外分发**（调试签名与正式签名不同，后续无法覆盖安装）
- Release 作业用正式密钥签名，并传入 `-p:AndroidPackageFormat=aab` 与 `AndroidPackageFormats=aab;apk`：同一次构建同时产出 AAB 与由 bundletool 从 AAB 生成的通用 APK
- 发布包 ABI 为 `android-arm64` + `android-arm`，覆盖 64 位与 32 位工控平板，由 `-p:AndroidReleaseAbis=true` 让 csproj 选用（CI 与本地打包脚本都会传入）。VS / 本地构建不传该开关，沿用 SDK 默认 ABI（`android-arm64` + `android-x64`），因此 x86_64 模拟器能原生运行；曾直接在 csproj 写死发布 ABI，导致 VS 部署到模拟器的 APK 只含 ARM 库、经指令翻译运行并与快速部署目录不匹配而闪退。注意不能用 `-p:RuntimeIdentifiers` 从命令行覆盖：全局属性会流到被引用的 `net10.0` 工程并报 NETSDK1083
- CI 产出的调试签名 APK 与发布包 ABI 相同，可直接安装到真机；模拟器安装请用 VS 部署
- 应用 ID 为 `io.github.coastred.devicepoller`（`ApplicationId`）。Android 以应用 ID 识别同一应用，对外发布后不能再改

正式签名配置分三步：生成密钥库 → 核对并备份 → 写入仓库 Secret。`keytool` 位于 JDK 的 `bin` 目录；密钥库与密码务必备份，丢失后将无法更新已安装的应用；密钥库文件、密码及其 Base64 内容都不要提交进仓库或写进任何文档。

#### 步骤 1：生成密钥库

密钥库放在仓库之外（下文以 `C:\keys` 为例）：

```shell
keytool -genkeypair -v -keystore C:\keys\devicepoller-release.jks -alias devicepoller -keyalg RSA -keysize 2048 -validity 10000
```

Windows 上 `keytool` 不在 PATH 时，用 JDK 里的完整路径执行（路径按本机实际 JDK 调整；.NET Android 工作负载自带的 JDK 通常在 `C:\Program Files\Android\openjdk\...\bin`）：

```powershell
& "C:\Program Files\Android\openjdk\jdk-21.0.13.1\bin\keytool.exe" -genkeypair -v -keystore C:\keys\devicepoller-release.jks -alias devicepoller -keyalg RSA -keysize 2048 -validity 10000
```

按提示填写（交互输入不回显）：

| 提示 | 填写 |
|---|---|
| 密钥库口令（两次） | 自定强密码并妥善保管 |
| 名与姓（CN）/ 组织（O） | 如 `DevicePoller` / `CoastRed`，组织单位可直接回车 |
| 城市 / 省份 / 国家代码 | 国家代码填两个字母，中国为 `CN` |
| 信息是否正确 | `y` |
| `<devicepoller>` 的密钥口令 | 直接回车（与密钥库口令相同；PKCS12 格式要求两者一致） |

`-validity 10000` 约 27 年，满足 Google Play 对签名有效期（至少到 2033 年）的要求。

#### 步骤 2：核对并备份

```shell
keytool -list -v -keystore C:\keys\devicepoller-release.jks
```

输出应包含别名 `devicepoller` 与 SHA-256 指纹。把 `.jks` 文件与密码一起备份到密码管理器或加密盘。

#### 步骤 3：写入仓库 Secret

在仓库目录下用 `gh` 直接写入（需已 `gh auth login`；Base64 由命令即时生成，不经剪贴板）：

```powershell
gh secret set ANDROID_KEYSTORE_BASE64 --repo CoastRed/DevicePoller --body ([Convert]::ToBase64String([IO.File]::ReadAllBytes('C:\keys\devicepoller-release.jks')))
gh secret set ANDROID_KEYSTORE_ALIAS --repo CoastRed/DevicePoller --body "devicepoller"
gh secret list --repo CoastRed/DevicePoller
```

密码建议在网页「Settings → Secrets and variables → Actions → New repository secret」手工录入 `ANDROID_KEYSTORE_PASSWORD`，避免留在本机命令历史；`ANDROID_KEY_PASSWORD` 无需配置（密钥口令与密钥库口令相同）。也可在网页端录入全部三个 Secret，Base64 用下面任一命令生成后复制：

```shell
# Linux
base64 -w0 devicepoller-release.jks
# macOS
base64 -i devicepoller-release.jks | tr -d '\n'
```

```powershell
# PowerShell
[Convert]::ToBase64String([IO.File]::ReadAllBytes('C:\keys\devicepoller-release.jks')) | Set-Clipboard
```


本地打包：`scripts/publish-android.ps1`

```powershell
.\scripts\publish-android.ps1                      # 调试签名 APK，仅限安装验证
.\scripts\publish-android.ps1 -Aab                 # 同时产出 AAB 与通用 APK
.\scripts\publish-android.ps1 -Version 0.2.5 -Aab -KeystorePath C:\keys\devicepoller-release.jks -KeystoreAlias devicepoller
```

正式签名的密码通过环境变量传入：`ANDROID_KEYSTORE_PASSWORD`（必填）、`ANDROID_KEY_PASSWORD`（可选，缺省同密钥库密码）。

### 4.2 iOS

- 只能在 macOS Runner 上编译。CI 作业以 `-p:EnableCodeSigning=false` 跑完整的设备端发布（Mono AOT + 裁剪），验证可打包
- Release 作业把 `.p12` 导入临时钥匙串、把描述文件安装到 `~/Library/MobileDevice/Provisioning Profiles/`，再从文件中解析签名身份与描述文件名称后签名产出 IPA；作业结束时删除临时钥匙串
- Bundle ID 为 `io.github.coastred.devicepoller`（`ApplicationId`），须先在 Apple Developer 后台登记 App ID 并创建描述文件
- 不包含上传 TestFlight / App Store Connect；启动图 `LaunchScreen.xib` 仍为模板空白页，正式发布前可按需美化

准备材料（在 macOS「钥匙串访问」中操作）：

1. 选中「Apple Distribution」（上架 / TestFlight）或「Apple Development」（真机调试）证书，导出为 `.p12` 并设置密码 → `IOS_P12_BASE64`、`IOS_P12_PASSWORD`
2. 从 Apple Developer 后台下载对应 App ID 的描述文件 `.mobileprovision` → `IOS_PROVISION_BASE64`

Base64 转换命令同 Android。

### 4.3 浏览器

- Avalonia 浏览器端需要 `wasm-tools` 工作负载对 SkiaSharp / HarfBuzz 做原生重链接，CI 与 Release 作业都通过 `actions/setup-dotnet` 的 `workloads` 输入安装
- 产物为静态站点目录，Release 作业压缩为 zip；部署时服务器需能正确返回 `.wasm` 的 MIME 类型（`application/wasm`）并启用 gzip / brotli 压缩

### 4.4 应用图标

- 移动端图标与桌面端 `DevicePoller/Assets/Icon.png`（源文件 `app-icon.svg`）是同一套设计：蓝色渐变底 + 白色脉冲线 + 橙色节点
- Android：Android 8+ 使用自适应图标 `Resources/mipmap-anydpi-v26/icon.xml`（渐变背景 `drawable/icon_background.xml` + 矢量前景 `drawable/icon_foreground.xml`，由启动器按系统形状裁切）；更低版本回退到 `Resources/mipmap-*/icon.png`；Android 12 以下的闪屏显示根目录 `Icon.png`（`splash_screen.xml`），Android 12+ 的闪屏直接复用自适应图标
- iOS：`Assets.xcassets/AppIcon.appiconset/icon-1024.png` 为 1024 单尺寸图标（不带圆角、无 Alpha 通道，由系统裁圆角），actool 生成全部规格并写入 `CFBundleIcons`
- 改动桌面端图标后运行 `scripts/generate-app-icons.ps1` 重新生成 Android 各密度位图与 iOS 图标（Windows 自带 GDI+，无需额外工具）；自适应图标的矢量前景与渐变背景需按 `app-icon.svg` 的几何参数手动同步

## 5. Secret 清单

发布到本仓库 Release 使用工作流内置的 `GITHUB_TOKEN`，不需要配置访问令牌。以下 Secret 仅在需要移动端正式签名时，于本仓库「Settings → Secrets and variables → Actions」中配置，或用 `gh secret set` 命令行写入（见 4.1 步骤 3）：

| 名称 | 何时必需 | 说明 |
|---|---|---|
| `ANDROID_KEYSTORE_BASE64` | Android 正式签名 | 密钥库文件 Base64 |
| `ANDROID_KEYSTORE_ALIAS` | Android 正式签名 | 密钥别名（如 `devicepoller`） |
| `ANDROID_KEYSTORE_PASSWORD` | Android 正式签名 | 密钥库密码 |
| `ANDROID_KEY_PASSWORD` | 可选 | 密钥密码，缺省同密钥库密码 |
| `IOS_P12_BASE64` | iOS 签名 | 签名证书（含私钥）`.p12` 的 Base64 |
| `IOS_P12_PASSWORD` | iOS 签名 | `.p12` 的密码 |
| `IOS_PROVISION_BASE64` | iOS 签名 | 描述文件 `.mobileprovision` 的 Base64 |

Android 签名密码在工作流中只经环境变量作为 MSBuild 属性传入，不出现在命令行与进程列表中；iOS 证书密码用于 `security import`，按 Apple 工具链要求经参数传入。

## 6. 发布步骤

1. 在 `Directory.Build.props` 修改 `<Version>`，提交并推送
2. 推送标签 `git tag v0.2.5 && git push origin v0.2.5`；或在 Actions 页手动运行 **Release**，填写版本号（如 `0.2.5` 或 `0.2.5-beta.1`）、更新说明（不会附带提交记录）并选择是否公开发布（不公开时上传为草稿，用户不可见、客户端也检测不到）
3. 等待工作流完成；未配置移动端签名的平台会在运行摘要中提示「打包已跳过」
4. 到本仓库的 Releases 页核对 Release 与附件；手动触发的草稿在确认无误后手动发布

## 7. 工作流维护说明

- `actions/setup-dotnet@v6` 的 `workloads` 输入负责安装 `android` / `ios` / `wasm-tools` 工作负载
- Android 作业显式使用 JDK 17（`JAVA_HOME_17_X64`），不使用 Runner 默认的更新版本
- `gh release upload --clobber` 负责把非 Velopack 附件追加到同一个 Release（草稿或正式均可），同一版本重复发布时覆盖同名附件
- 移动端与桌面端共用同一套 AOT / 裁剪警告列表（`AOT_WARNINGS_AS_ERRORS`），新增警告码时两处工作流同步修改