# DevicePoller

## 安装与自动更新

- 源码仓库为私有仓库；发布产物统一托管在公开仓库 **[CoastRed/DevicePoller-Releases](https://github.com/CoastRed/DevicePoller-Releases/releases)**，程序内自动更新通过该仓库「最新版 Release」的下载直链读取 `releases.{channel}.json` 与包文件，不经过 GitHub API，不受匿名限频影响，也不需要任何令牌
- 安装形态由 [Velopack](https://velopack.io/) 生成，每个平台一个独立通道（`win-x64` / `linux-x64` / `osx-x64` / `osx-arm64`）：
  - Windows：`DevicePoller-win-x64-Setup.exe`（按用户安装到 `%LocalAppData%\DevicePoller`，无需管理员权限，创建桌面与开始菜单快捷方式）；`DevicePoller-win-x64-Portable.zip`（绿色包，解压到任意目录直接运行）
  - macOS：`.pkg` 安装包与 `.app` 便携 zip（未做签名与公证，首次打开需在系统设置中允许）
  - Linux：`DevicePoller-linux-x64.AppImage`（`chmod +x` 后直接运行）
- 更新行为：启动 5 秒后后台检查一次（可在「设置」页关闭「启动时自动检查更新」）；发现新版本时弹窗提示，点「立即更新」会跳转到设置页并显示下载进度，下载完成后点「重启以更新」应用；也可以稍后在设置页手动检查、下载
- 更新会整体替换程序目录，因此用户数据不再放在 exe 旁边：工程配置保存在 SQLite 数据库 `%AppData%\DevicePoller\DevicePoller.db`，日志位于 `%AppData%\DevicePoller\logs\`（Linux / macOS 为 `~/.config/DevicePoller/`，Android / iOS 为应用沙箱内的应用数据目录）
- 旧版用户迁移：使用绿色包解压覆盖原目录后，首次启动会自动把旁边的工程文件与 `logs/` 迁移到新位置；使用安装包则需手动把旧的 `DevicePoller.project.json` 复制到 `%AppData%\DevicePoller\`。首次启动时若数据库为空且存在旧的 `DevicePoller.project.json`，会自动导入数据库，原 JSON 文件保留作备份（数据库损坏时删除 `DevicePoller.db` 即可重新导入）
- 当前为开发运行（`dotnet run`）或旧版 zip 时，设置页会提示「不支持自动更新」

### 发布流程（维护者）

- 推送 `v*.*.*` 标签或在 Actions 页手动运行 **Release** 工作流；手动触发需填版本号（如 `0.2.0` 或 `0.2.0-beta.1`），可选填更新说明（支持多行，不会附带提交记录），并选择是否公开发布（不发布时上传为草稿，用户不可见、客户端也检测不到）
- 四个 RID 分别在对应架构的原生 Runner 上完成 Native AOT 发布后，用 `vpk pack` 打包并生成增量包，最后合并上传到发布仓库的同一个 GitHub Release
- 移动端与浏览器端随同一个 Release 一起打包：Android 产出正式签名的通用 APK 与 AAB，iOS 产出签名 IPA，浏览器端产出 WebAssembly 站点 zip，均作为附件追加到同一个 Release；移动端签名为可选配置，未配置对应 Secret（`ANDROID_KEYSTORE_*`、`IOS_P12_*` / `IOS_PROVISION_BASE64`）时跳过该平台并在运行摘要中提示，桌面端发布不受影响
- CI 工作流每次推送都会打包 Android 调试签名 APK（供安装验证）、iOS 未签名发布与浏览器站点，把移动端打包问题拦截在合入前；版本号规则、签名密钥生成与本地打包脚本见 [docs/发布与CICD.md](docs/发布与CICD.md)
- 依赖仓库 Secret `RELEASES_REPO_TOKEN`：对发布仓库具有 `Contents: Read and write` 权限的 fine-grained PAT（`GITHUB_TOKEN` 不能写入另一个仓库）
- CI 中的 `vpk` 工具版本必须与 `Directory.Packages.props` 中的 `Velopack` 包版本一致（当前 1.2.161），升级时两处同步修改
- 本地验证打包（推荐 VS 界面）：先执行一次 `dotnet tool install -g vpk --version 1.2.161`，之后在 Visual Studio 中右键 `DevicePoller.Desktop` → 发布 → 选择配置文件 **LocalVpkSetup**（版本号在仓库根目录 `Directory.Build.props` 的 `<Version>` 里改），发布完成会自动调用 vpk 打包到 `publish\vpk\<版本>\`（目录内全部文件即一次 Release 的上传内容，可重复发布同一版本）；等价命令行为 `dotnet publish DevicePoller.Desktop/DevicePoller.Desktop.csproj -p:PublishProfile=LocalVpkSetup`

## 程序结构

- `DevicePoller.Desktop`：桌面启动壳，程序集名 `DevicePoller`，可执行文件为 `DevicePoller(.exe)`；在 `Program.Main` 最先调用 `VelopackApp.Build().Run()` 处理安装 / 更新钩子，并注入 `VelopackUpdateService`
- `DevicePoller`：UI 与 ViewModel 主库，程序集名 `DevicePoller.App`（与启动壳区分，避免发布输出中同名 dll 互相覆盖；XAML 资源前缀为 `avares://DevicePoller.App/`）
- `DevicePoller.Core`：协议、配置、串口 / 网络等与界面无关的核心库；自动更新抽象 `IUpdateService` 与用户数据目录 `AppPaths` 位于主库 / 核心库，桌面端实现放在启动壳；工程配置持久化抽象 `IProjectStore` 与 SQLite 实现也位于此

## 数据存储

- 工程配置通过 `IProjectStore` 持久化：Windows / Linux / macOS / Android / iOS 使用 `Microsoft.Data.Sqlite` + `SQLitePCLRaw.bundle_e_sqlite3`（原生库随 NuGet 包覆盖全部平台，兼容 Native AOT 发布）；浏览器端（WebAssembly）无法直接加载 e_sqlite3 原生库，回退为 JSON 文件存储（行为与改造前一致）
- 数据库表：`project_info`（键值：结构版本、语言、日志 / 主题 / 更新设置）+ 每类顶层实体一张表（`connections`、`monitor_groups`、`monitor_write_scripts`、`simulator_servers`、`simulator_write_scripts`、`socket_sessions`、`serial_sessions`），每行保留 `sort_order` 排序列与名称 / 分组列，嵌套细节以 JSON 负荷（`payload` 列）保存；每次保存在一个事务内整体覆盖，WAL + `synchronous = NORMAL` 避免界面变更高频保存时逐次 fsync
- 模型新增嵌套字段时无需修改表结构；顶层新增实体类型时在 `SqliteProjectStore` 中新增表与读写映射并递增 `SchemaVersion`（`PRAGMA user_version`）

## 多语言

- 资源底座：`DevicePoller/Localization/Strings.resx`（中文中性资源）与 `Strings.en.resx`
- XAML 使用 `{l:Localize {x:Static loc:StringsKeys.KeyName}}`
- C# 兼容查询继续使用 `LangStrings.Get/Format`，已跟随 ResXLocalization 当前文化
- 语言切换入口在「设置」页，选择后写入工程数据库并在下次启动前恢复
- 功能码与数据类型枚举使用 `{l:LocalizeEnum}`，枚举键规则见 `LocalizationEnumKeys`

## 验证

```shell
dotnet build ./DevicePoller.Desktop/DevicePoller.Desktop.csproj
dotnet test ./DevicePoller.Core.Tests/DevicePoller.Core.Tests.csproj
dotnet build ./DevicePoller.Browser/DevicePoller.Browser.csproj
dotnet build ./DevicePoller.Android/DevicePoller.Android.csproj -c Release
```