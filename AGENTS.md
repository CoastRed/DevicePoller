# DevicePoller 项目规范

本文件适用于本仓库全部 .NET / C# 项目。仓库级规则优先于全局 AGENTS.md；全局规范中与本文件冲突的条款以本文件为准，其余条款继续生效。

## 一、代码组织（region 分组）

- 较长文件（约 60 行以上）使用 `#region` 按职责分组，`#region` 与 `#endregion` 必须成对出现、不得交叉嵌套
- 常用分组参考：
  - ViewModel：`字段与构造` / `可观察属性` / `计算属性与静态选项` / `命令` / `私有方法` / `生命周期`
  - 通信类：`字段与构造` / `连接管理` / `数据读写` / `私有辅助`
- 分组名使用简体中文；枚举、record、短小的纯函数文件可省略 region

## 二、命名

- 私有实例字段统一使用 `_camelCase` 风格（如 `_client`、`_pollingJob`、`_refreshTimer`）
- 构造函数参数与局部变量使用 `camelCase`
- 公共成员保持 PascalCase 不变

## 三、MVVM 可观察属性（分部属性）

- 使用 `[ObservableProperty]` 时必须声明为**分部属性**，不再使用分部字段：

```csharp
[ObservableProperty]
public partial string Name { get; set; }
```

- 属性名使用 PascalCase；类内全部引用（构造函数赋值、`OnXxxChanged`、命令逻辑等）同步使用属性名
- `[NotifyPropertyChangedFor]` 等配套特性继续标注在属性声明上
- 初始值优先写在属性初始化器上；依赖构造参数的初始值在构造函数中赋值

## 四、验证

- 每次改动后运行 `dotnet build` 与 `dotnet test`（DevicePoller.Core.Tests）确认；构建与测试必须全绿
- 改动样式 / 布局后运行 `dotnet test DevicePoller.RenderingTests`：用 Avalonia.Headless + Skia 把外壳与各页面离屏渲染到 `artifacts/render/`（git 忽略）供查看；宿主的资源与样式清单须与 App.axaml 一致，由 `RenderHostFidelityTests` 守护

## 五、View 与 ViewModel 拆分原则

- 非必要不拆分：保持"一个页面一对 View / ViewModel"的最小结构，不为分层而分层
- 仅当 View 在项目中**已被实际复用**（至少 2 处使用）时，才值得独立成对的 View / ViewModel；"未来可能会复用"不构成拆分理由
- 页面内的卡片、面板等局部区域，优先作为宿主 ViewModel 的属性 / 命令组存在（用 region 分组管理），不单独成对
- 拆分前自检：该 View 当前在项目中被几处使用？少于 2 处则不拆；仅充当子 DataContext 容器、没有对应 View 文件的 ViewModel 应并入宿主 ViewModel

## 六、移动端分层 View 规则

- **ViewModel 永远一份**：桌面与移动端共用同一 ViewModel，禁止出现 `XxxMobileViewModel`
- **View 按信息结构是否相同决定分叉**：仅宽度不同的页面沿用同一个 View，用 `ContainerQuery` 做响应式；信息结构不同（桌面多栏并排 vs 移动端“列表 → 详情”栈式）时新增 `XxxMobileView.axaml`，DataContext 仍是同一个 ViewModel，放在与桌面 View 同一目录
- 移动 View 在 `ViewLocator.MobileFactories` 登记，形态判定统一走 `FormFactor.DeviceClass`（桌面 / 平板 / 手机，启动时按设备确定、旋转不切换）：仅手机档取移动路由，桌面与平板沿用桌面 View 并用容器查询加固；未登记移动 View 的页面自动沿用桌面 View
- 移动端“列表 → 详情”导航复用目的地已有的 `NavigationPage` 返回栈，经 `MobilePage.PushAsync` 压入 `ContentPage`，页面内容由 ViewLocator 按形态解析；不在 ViewModel 中新增导航状态
- 移动端定位为查看 + 轻操作 + 编辑（范围见 `docs/移动端适配PRD.md`）：表单与脚本页沿用既有 ViewModel，以全屏表单 / 覆盖层 / 压栈页呈现，不新增 ViewModel；桌面已有缺口移动端不先补

## 七、文件组织与工程约定

- **一类型一文件**：`ViewModels`、`Models`、`Services` 下的类型各自独立成文件，文件名与类型名一致；仅供单个类使用的极小辅助类型（几行的事件参数 / 选项 record）可留在该类文件中；嵌套私有类型随所属类，不单独成文件
- **功能子目录不改变命名空间**：`ViewModels/Plc/{Connection,Client,Monitor,Simulator}/` 这类子目录只用于组织文件，命名空间仍为 `DevicePoller.ViewModels.Plc`，避免 XAML `xmlns` 与测试引用随目录变动
- **样式作用域**：跨 3 个以上页面的样式类放 `App.axaml` 引入的全局样式文件；仅单页使用的放该视图的 `UserControl.Styles` 或本地 `StyleInclude`；视图本地对全局样式类只允许写差异 Setter，不得复制完整定义（伪类 / 后代样式须与其基础类同作用域；由 `StyleDuplicationGuardTests` 守护，例外须在该测试的白名单中写明原因）
- **日志通道**：App 层（ViewModel / View / Services）统一用静态 `Serilog.Log.ForContext<T>()`，不做构造注入；Core 层统一注入 `ILogger`（经 `ILoggerFactory.CreateLogger`）；两者共用同一 `LoggingLevelSwitch`，等级语义见 `docs/plans/2026-12-22-日志优化实施计划.md`
