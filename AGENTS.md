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

## 五、View 与 ViewModel 拆分原则

- 非必要不拆分：保持"一个页面一对 View / ViewModel"的最小结构，不为分层而分层
- 仅当 View 在项目中**已被实际复用**（至少 2 处使用）时，才值得独立成对的 View / ViewModel；"未来可能会复用"不构成拆分理由
- 页面内的卡片、面板等局部区域，优先作为宿主 ViewModel 的属性 / 命令组存在（用 region 分组管理），不单独成对
- 拆分前自检：该 View 当前在项目中被几处使用？少于 2 处则不拆；仅充当子 DataContext 容器、没有对应 View 文件的 ViewModel 应并入宿主 ViewModel
