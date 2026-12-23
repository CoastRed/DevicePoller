# DevicePoller 产品需求文档（PRD）

| 项 | 内容 |
|----|------|
| 文档状态 | 活文档（Living Document），随决策持续更新 |
| 当前版本 | v0.1（基于 2026-11-10 需求共识整理） |
| 产品名称 | DevicePoller |
| 目标框架 | .NET 10（LTS）/ Avalonia 12.1.4 |
| 适用范围 | DevicePoller 全部工程与衍生文档 |

---

## 1. 产品概述

### 1.1 一句话定位

面向全球工控工程师的跨平台联调调试工具：以 Modbus（TCP / RTU）主从联调起步，逐步扩展传感器等硬件调试能力，远期引入 AI 辅助功能。

### 1.2 名称由来

- **DevicePoller = Device（设备）+ Poller（轮询者）**
- 血统致敬行业事实标准 Modbus Poll；poller 同时是运维圈通用术语（参见 LibreNMS 分布式 poller），工控人零学习成本
- 不锁定 Modbus / PLC，覆盖后期传感器、仪表等设备扩展
- 检索独立性已验证：无产品级撞名（DevPoll 因 dev 歧义否决；DeviceHub 系被 Pitney Bowes / Sennheiser / Acumatica 等占用；PollCat 撞活跃恶意软件；Diting 撞东北大学工控安全团队——完整否决名单见附录 B）

### 1.3 目标用户

- 全球工控 / 自动化工程师（PLC 调试、现场联调、设备维护）
- 嵌入式 / IoT 开发者（Modbus 从站设备开发验证）
- 集成商与售前工程师（现场联调、售后排障）

### 1.4 商业路线

1. 前期：免费使用，闭源（本地私有 Git 仓库）
2. 中期：扩展硬件控制（传感器等），保持免费引流
3. 远期：商业化（付费版本 / 增值功能），预留国际化与授权体系

### 1.5 品牌基调

- Slogan 预案：DevicePoller — Poll your devices, hear them talk
- 界面简体中文优先，全量文案走 resx 资源，为国际化预留

---

## 2. 现状：解决方案结构（已存在）

用户已通过 Avalonia 官方多端模板创建解决方案，**开工前以此为准，不推翻**：

```text
DevicePoller/
├── DevicePoller.slnx              # XML 格式解决方案
├── DevicePoller/
│   ├── Directory.Packages.props   # NuGet 中央包管理（CPM）
│   ├── DevicePoller/              # 主共享项目（UI + ViewModel，五端共用）
│   │   ├── App.axaml(.cs)         # 应用入口，三种生命周期分发
│   │   ├── ViewLocator.cs         # ViewModel→View 反射路由
│   │   ├── Views/                 # MainWindow、MainView
│   │   ├── ViewModels/            # MainViewModel、ViewModelBase
│   │   └── Assets/
│   ├── DevicePoller.Desktop/      # Windows/Linux/macOS 启动壳（net10.0）
│   ├── DevicePoller.Android/      # Android 启动壳（net10.0-android）
│   ├── DevicePoller.iOS/          # iOS 启动壳（net10.0-ios）
│   └── DevicePoller.Browser/      # WASM 启动壳（net10.0-browser，实验性）
└── docs/PRD.md                    # 本文档
```

关键事实：

| 项 | 值 |
|----|----|
| Avalonia | 12.1.4（CPM 统一版本） |
| CommunityToolkit.Mvvm | 8.4.2 |
| 主项目 TFM | net10.0，Nullable=enable，LangVersion=latest |
| 移动端 | Android / iOS 壳工程已就绪（比原计划提前） |
| Browser | WASM 端为模板自带；无串口能力，TCP 能力待验证，定位为实验性 |

### 2.1 目标结构演进（待实施）

在现有结构上增量演进，不推翻模板：

```text
DevicePoller/                      # 解决方案根
├── DevicePoller.Core/             # 通讯与业务核心（平台无关，禁止引用 UI / Avalonia）
│   ├── Abstractions/              #   跨模块复用的协议抽象：IProtocolClient、IProtocolClientFactory
│   ├── Client/                    #   协议客户端装饰器（弹性重连 / 通讯日志）与类型化读写扩展
│   ├── Modbus/                    #   FluentModbus 封装：主站客户端、值编解码、从站模拟（Simulator/）
│   ├── Serial/  Socket/           #   串口 / 网络会话抽象与实现（System.IO.Ports / TouchSocket）
│   ├── Messaging/                 #   收发编码、校验 / 结束符、脚本匹配（Socket 与串口共享）
│   ├── Configuration/             #   工程模型、SQLite / JSON 存储与用户数据目录
│   └── Logging/                   #   日志限流
├── DevicePoller/                  # UI + ViewModel（Avalonia + CommunityToolkit，MVVM）
│   ├── Services/                  #   组合根（ServiceRegistration / AppLogging / PlatformServices）、对话框 / Toast / 主题 / 更新抽象
│   ├── ViewModels/  Views/        #   按功能分子目录、一类型一文件；移动端按信息结构分叉 View，ViewModel 只一份
│   ├── Behaviors/  Styles/        #   附加属性行为；跨页面共享样式（作用域规则见 AGENTS.md 七）
│   └── Localization/  Navigation/ #   ResX 本地化；目的地注册与移动端返回栈
├── DevicePoller.Core.Tests/       # xUnit 单元测试（含样式作用域守卫）
└── DevicePoller.Desktop / .Android / .iOS / .Browser   # 平台壳，不含业务代码
```

分层纪律：

1. `DevicePoller.Core` 禁止引用任何 UI / Avalonia 程序集，保证移动端与未来商业化整体复用
2. UI 与 ViewModel 严格 MVVM：View 零逻辑，交互全部在 ViewModel
3. 所有外部通讯依赖通过 `Abstractions` 接口注入，可 Mock 可替换

---

## 3. 功能需求

### 3.1 一期 MVP（FR-100 系列）

| 编号 | 功能 | 需求描述 |
|------|------|----------|
| FR-101 | 连接管理 | 新建/编辑/删除连接；支持 Modbus TCP（IP、端口、从站号、超时）与 Modbus RTU（串口、波特率、校验位、数据位、停止位、从站号）；连接状态可视化（未连接/连接中/已连接/异常）；多连接并行，各自独立会话 |
| FR-102 | 手动读写 | 按功能码四分区操作：01 线圈、02 离散输入、03 保持寄存器、04 输入寄存器；支持读、写单/多（线圈与保持寄存器）；操作即时反馈（成功/失败/超时/异常码） |
| FR-103 | 轮询监视 | 每连接可配置轮询任务（功能码、起始地址、数量、周期、启停）；实时表格刷新；值显示格式切换（位/十进制/十六进制/浮点）；按功能码分四个 Tab 展示（01/02/03/04），线性表格，不做自由布局编辑器 |
| FR-104 | 通讯日志 | 两级日志：应用层解析日志默认记录（功能码、地址、值、耗时、异常）；原始报文 hex dump 可选开关（MBAP/RTU 帧），默认关闭；日志滚动文件存储 |
| FR-105 | 工程配置持久化 | 一个 SQLite 数据库（`DevicePoller.db`）= 一个工程：包含多个连接配置；每个连接绑定自己的轮询定义（周期、范围、开关）；日志等级亦持久化于工程数据库；顶层实体按行存储、嵌套细节以 JSON 负荷保存；数据库为空时自动导入旧版 JSON 工程文件（原文件保留作备份） |
| FR-106 | 从站模拟器 | 主从双模式中的从站侧：模拟一台 Modbus 从站（TCP/RTU），提供静态寄存器表与手动编辑值，供对方系统联调读写；不做数据变化脚本（二期再议） |
| FR-107 | 日志等级动态调整 | 界面修改日志等级：即时生效（LoggingLevelSwitch）+ 异步写回工程 JSON（重启保留）；无需重建 Logger |

### 3.2 二期（规划中，不承诺排期）

- 数据录制与回放、寄存器曲线图、多从站批量扫描
- 从站模拟数据变化脚本（递增/正弦/随机）
- 自动化测试用例编排（用例导入、断言、测试报告导出）
- 品牌协议扩展：西门子 S7、三菱 MC、欧姆龙 Fins（经 `IProtocolClient` 抽象接入）
- 安装器 / 自动更新、历史数据查询（SQLite）
- 国际化多语言包落地（中/英优先）

### 3.3 远期（AI 功能预留）

- 名字已留空间：Poller 本身不锁功能边界，AI 能力以助手形态叠加（如"AI 解释报文异常""AI 推测寄存器含义""AI 生成轮询方案"）
- 架构要求：通讯层与 UI 层解耦（已满足），AI 模块以独立服务注入，不侵入 Core 协议层

---

## 4. 非功能需求（NFR）

| 编号 | 类别 | 需求 |
|------|------|------|
| NFR-01 | 跨平台 | 桌面三平台（Windows/Linux/macOS）发布；Windows 为开发与验收优先；Linux/macOS 每里程碑 GitHub Actions 构建冒烟；Android/iOS 壳就绪，移动端发布节奏后置 |
| NFR-02 | 移动端策略 | 功能按连接类型组织：移动端通过能力检测隐藏串口入口（仅 TCP）；Core 层不做任何平台判断 |
| NFR-03 | MVVM 纪律 | ViewModel 全复用，View 零逻辑；布局响应式适配窗口/屏幕尺寸；个别页面（如寄存器表格）在移动端体验不可接受时才做独立 View 变体 |
| NFR-04 | 国际化 | 所有 UI 文案走 resx 资源，禁止硬编码；简体中文为默认语言 |
| NFR-05 | 可测试性 | Core 层单元测试覆盖协议封装、配置模型、轮询状态机；外部依赖一律接口化 |
| NFR-06 | 可观测性 | 通讯日志分级（FR-104）；异常不静默吞掉；结构化日志消息模板 |
| NFR-07 | 分发 | dotnet publish 自包含单文件（三平台各一份 zip）；不做安装器与自动更新（二期再议） |
| NFR-08 | 编码规范 | 遵循仓库 AGENTS.md：文件范围命名空间、可空引用类型正确标注、异步方法 Async 后缀、禁止 .Result/.Wait()、xUnit 断言用内置 Assert |

---

## 5. 技术架构

### 5.1 技术栈

| 层 | 选型 | 说明 |
|----|------|------|
| UI 框架 | Avalonia 12.1.4 | FluentTheme；DiagnosticsSupport 仅 Debug |
| MVVM | CommunityToolkit.Mvvm 8.4.2 | 源代码生成器（ObservableProperty 等） |
| DI | Microsoft.Extensions.DependencyInjection | Core 服务注册； ViewModel 构造注入 |
| Modbus | FluentModbus（MIT） | TCP/RTU 主从双端；异步 API |
| 串口 | System.IO.Ports | RTU；桌面端能力，移动端隐藏 |
| 日志 | Serilog.Extensions.Logging + Serilog.Sinks.File | LoggingLevelSwitch 动态等级 |
| 配置 | System.Text.Json | 工程 JSON 读写 |
| 测试 | xUnit | 内置 Assert；不引入 FluentAssertions（v8 商用收费，商业路线风险） |

### 5.2 核心抽象（Core 落地时定义）

```csharp
public interface IProtocolClient : IDisposable
{
    void Connect();
    void Disconnect();
    bool IsConnected { get; }
    bool[] ReadCoils(byte slaveId, ushort start, ushort count);
    bool[] ReadDiscreteInputs(byte slaveId, ushort start, ushort count);
    ushort[] ReadHoldingRegisters(byte slaveId, ushort start, ushort count);
    ushort[] ReadInputRegisters(byte slaveId, ushort start, ushort count);
    void WriteSingleCoil(byte slaveId, ushort start, bool value);
    void WriteMultipleCoils(byte slaveId, ushort start, bool[] values);
    void WriteSingleRegister(byte slaveId, ushort start, ushort value);
    void WriteMultipleRegisters(byte slaveId, ushort start, ushort[] values);
}
```

设计要点：

1. 接口为同步语义（FluentModbus 5.3.2 同步阻塞 IO；其 Async 变体返回类型受 Span 生命周期限制，M3 轮询引擎评估迁移），调用方负责在后台线程执行，禁止在 UI 线程直接调用
2. 线圈读取返回位打包字节（Modbus 协议 LSB 在前），Core 内解包为布尔数组

3. `IProtocolClient` 是协议中立抽象——Modbus 是第一个实现，S7/MC/Fins 是后续实现，UI 不感知协议差异
4. 轮询引擎（每连接一个轮询调度器）属于 Core，基于定时器异步并发，不阻塞 UI 线程
5. 从站模拟器走 FluentModbus 的 Server 端 API（ModbusTcpServer.AddUnit / GetHoldingRegisterBuffer 等），独立于客户端抽象

### 5.3 数据流

```text
UI(Views) ⇄ ViewModel(CommunityToolkit) ⇄ Core 服务(IProtocolClient/轮询引擎/配置)
                                              │
                                              ├─ FluentModbus（TCP/RTU）
                                              ├─ System.IO.Ports（串口）
                                              └─ Serilog（文件日志）
```

---

## 6. 关键决策记录（ADR 摘要）

| 编号 | 决策 | 理由 | 备注 |
|------|------|------|------|
| ADR-01 | 通讯库选 FluentModbus | MIT、异步 API、TCP/RTU 主从双端、纯托管跨平台、活跃维护 | NModbus 为备选（案例多但偏同步） |
| ADR-02 | 不引入 FluentAssertions | v8 起商用收费，与商业路线冲突 | 用 xUnit 内置 Assert |
| ADR-03 | 日志用 Serilog | LoggingLevelSwitch 一等公民支持动态等级；滚动文件成熟 | 等级持久化于工程 JSON，界面改等级即时生效 |
| ADR-04 | 一期不引入数据库 | JSON 工程配置透明可分享，符合工控习惯 | SQLite 留待历史数据查询需求（工程配置部分已由 ADR-10 取代） |
| ADR-05 | 多连接第一天就设计 | 多设备联调是常态，后期补会伤架构 | 异步 API 天然并发 |
| ADR-06 | RTU 移动端用能力检测 | System.IO.Ports 不支持 Android/iOS；Core 平台无关 | UI 入口处隐藏，不编译剔除 |
| ADR-07 | macOS 包走 GitHub Actions | 开发机为 Windows，无本地 macOS 构建 | 私有仓库免费额度足够；流水线将来复用于移动端 |
| ADR-08 | 保留模板 Browser 端 | 模板自带；无串口能力，定位实验性 | 不投入，不删除 |
| ADR-09 | 依赖引入纪律 | 任何新 NuGet 包引入前须经确认 | CPM：版本一律登记 Directory.Packages.props |
| ADR-10 | 工程配置持久化改为 SQLite | 原子写入抗损坏、单文件跨平台、后续可扩展查询；Microsoft.Data.Sqlite + SQLitePCLRaw 原生库覆盖 Windows / Linux / macOS / Android / iOS 且兼容 Native AOT | 浏览器端 WASM 无法加载 e_sqlite3（需 wasm-tools-net10 原生重链接且数据仅在内存），回退 JSON 存储（ADR-08）；历史数据查询仍待后续需求 |

---

## 7. 里程碑

| 里程碑 | 内容 | 验收标准 |
|--------|------|----------|
| M0（已完成） | 模板脚手架 + 本 PRD | 解决方案可构建，PRD 评审通过 |
| M1 | Core 工程 + IProtocolClient 抽象 + FluentModbus 封装 + 单元测试 | Core 无 UI 依赖；TCP 连真实/模拟从站读写通过；测试绿 |
| M2 | 连接管理 + 手动读写 UI | 桌面端可对真实 PLC/从站模拟器完成四类寄存器读写 |
| M3 | 轮询监视 + 通讯日志 + 工程配置 + 从站模拟器 | MVP 功能全通；三平台构建产出；日志等级界面动态调整生效 |
| M4 | 三平台冒烟 + resx 文案迁移 + 打包脚本 | GitHub Actions 三平台产物；文案全走资源 |
| M5+ | 二期功能（见 3.2） | 按需排期 |

---

## 8. 风险与开放问题

| 编号 | 风险/问题 | 状态 | 应对 |
|------|-----------|------|------|
| R-01 | 模板含 Browser 端，_serial 不可用 | 已决策（ADR-08） | 保持实验性，不投入 |
| R-02 | iOS 构建需 macOS | 已决策（ADR-07） | GitHub Actions；移动端发布后置 |
| R-03 | Serilog 与 CPM 版本登记 | 开放 | 引入时锁定版本至 Directory.Packages.props |
| R-04 | 工程_JSON 兼容性（后续加字段） | 开放 | 配置模型设计时预留版本字段 |
| R-05 | ViewLocator 反射与裁剪（AOT）兼容 | 开放 | 模板已标注 RequiresUnreferencedCode；移动端发布前评估 |
| R-06 | FluentModbus RTU 在 Linux 串口行为差异 | 开放 | M3 里程碑 Linux 冒烟覆盖 RTU 用例 |

---

## 附录 A：一期 UI 信息架构（草案）

```text
主窗口
├── 连接管理面板（侧栏或首页列表）
│   ├── 新建连接（TCP/RTU 表单）
│   └── 连接列表（状态徽标、连接/断开操作）
├── 连接工作区（每连接一个 Tab/页）
│   ├── 寄存器监视（01/02/03/04 四 Tab）
│   ├── 手动读写面板
│   ├── 轮询任务配置（每连接绑定）
│   └── 通讯日志页（解析日志 + hex 开关）
└── 从站模拟器（独立模式页）
    └── 寄存器表编辑 + 服务启停
```

## 附录 B：命名否决名单（避免重复提案）

| 名称 | 否决原因 |
|------|----------|
| DevPoll | dev 指代开发（developer/development）歧义 |
| PollCat | 2026 年伊朗 APT 组织 Mirage Kitten 的活跃 RAT 恶意软件名，SEO 与安全声誉灾难 |
| Diting（谛听） | 东北大学"谛听"工控安全团队同域占用（ditecting.com） |
| Wisp | YC S25 AI 助手公司 Wisp AI + WISP（无线 ISP/信息安全计划）缩写泛滥 |
| Kelvin | kelvin.ai 工业 AI 平台（"连接智能与机器"），同域直接撞车 |
| DeviceHubPoll / DeviceHub | Pitney Bowes / Sennheiser / Acumatica / DeviceHub.ai 多方占用 |
| FieldTalk | Focus SW 商业 Modbus 库同名 |
| ModTalk / ModMate / PlcTalk 等 | 锁定 Modbus/PLC，违背泛化路线 |
| Kirin / Qilin / Kylin | 麒麟啤酒 + 华为麒麟芯片 + 麒麟操作系统三重占用 |
| Heron | Apache Heron 流计算框架 |
| Reg 系（RegSpy/RegWatch 等） | 用户明确排除 |
| FluentAssertions | 非命名，但作为依赖被否：v8 商用收费 |

## 附录 C：变更记录

| 日期 | 版本 | 变更 |
|------|------|------|
| 2026-11-10 | v0.1 | 基于需求共识会议（12 轮决策）建立初始 PRD；记录现有解决方案结构（Avalonia 模板五端工程） |
| 2026-11-10 | v0.2 | M1 交付：Core 通讯层（IProtocolClient/FluentModbus 封装，8 项回环测试通过）；M2 交付：连接管理 + 手动读写 UI（DI 接入、Debug 内置模拟从站）；接口定为同步语义并经 DLL 反射核实 FluentModbus 5.3.2 API |
| 2026-11-10 | v0.3 | M3 交付：轮询引擎（PeriodicTimer + 四区快照）、轮询监视四区 Tab、Serilog 滚动文件日志 + LoggingLevelSwitch 界面动态等级、工程 JSON 存取（连接/轮询/日志等级持久化，退出自动保存）、从站模拟器正式化（Core 封装 + 独立模式页 + 500ms 刷新的可编辑寄存器表）；9 项测试通过 |
| 2026-11-10 | v0.4 | 修复从站模拟器启动崩溃（未启动误抛 ObjectDisposedException）：未启动编辑进入待应用缓存、停止保留状态供重启延续；移除冗余 DEVICEPOLLER_SIMULATOR 调试开关（与正式从站模拟器抢占 1502 端口） |
| 2026-11-10 | v0.5 | M4 交付：UI 全量文案迁移 resx（默认简体中文 + 英文资源，自定义 L 标记扩展）；GitHub Actions 三平台构建/测试/发布流水线；本地 publish.ps1 打包脚本；M3 遗漏的轮询监视 UI 补齐（四区 Tab）；运行产物加入 .gitignore |
| 2026-11-11 | v0.6 | 主界面重构：SplitView 汉堡菜单导航（主站联调/从站模拟器）+ 底部状态栏（连接状态/从站状态/工程状态/日志等级/版本）；连接列表逻辑拆分至 MasterViewModel，页面经 ViewLocator 路由；补默认连接名本地化键 |
| 2026-11-11 | v0.7 | 汉堡按钮移至内容区顶部（折叠后仍可展开，旁显页面标题）；移除保存工程按钮，新建/删除连接与日志等级变更自动保存工程（状态栏保留保存状态反馈） |
| 2026-11-11 | v0.8 | 新建连接改为模态对话框（名称/传输/地址/端口/超时；地址空默认 127.0.0.1、传输默认 TCP、端口默认 502、超时默认 1s）；ConnectionView 连接参数改为只读展示（创建后不可修改）；新增 IDialogService 桌面对话框服务 |
| 2026-11-11 | v0.9 | 新建连接对话框表单重构：共享 Grid 统一标签列（120）与输入列（260），输入框与选择框严格对齐；窗口高度自适应（SizeToContent=Height），TCP/RTU 切换无空隙 |
| 2026-11-11 | v1.0 | 功能码下拉显示本地化名称（01 读线圈 / 03 读保持寄存器 / 06/16 写保持寄存器 等六项，中英资源齐备）；新增 FunctionCodeDisplayConverter 与三处 ComboBox ItemTemplate |
| 2026-11-11 | v1.1 | 修复 DataGrid 数据不显示：App 缺少 DataGrid 主题样式（Avalonia 11 起 DataGrid 样式拆分至独立包），App.axaml 补 StyleInclude（avares://Avalonia.Controls.DataGrid/Themes/Fluent.xaml）；影响轮询监视四区表格与手动读取结果表 |
| 2026-11-11 | v1.2 | 轮询监视重构：移除四区 Tab，结果统一单表格显示并新增区类型列（线圈/离散输入/保持寄存器/输入寄存器，随轮询功能码锁定）；各区域高度固定（读取表 240、轮询表 260，行多内部滚动）；页级 ScrollViewer 兜底；轮询状态行与按钮分行消除重叠 |
| 2026-11-11 | v1.3 | ConnectionView 布局二次重构：移除页级 ScrollViewer（页面整体不滚动）；标题/参数卡固定高，读写区与轮询区等比分割（*/*）弹性自适应窗口；两卡内 DataGrid 弹性填满并内部滚动；写入卡底部对齐 |
| 2026-11-11 | v1.4 | 修复轮询表格溢出：四卡片 ClipToBounds 裁剪溢出绘制；主窗口固定默认尺寸 1100×720 与最小尺寸 960×600，防止窗口过矮挤压等比行；轮询配置行标签垂直居中确认 |
| 2026-11-11 | v0.9 | 读写拆分为独立操作（读取区/写入区各自功能码、从站号、参数与命令，共享连接级并发门）；传输类型显示完整名称（Modbus Tcp / Modbus Rtu，Core 新增 ModbusTransportDisplay） |
| 2026-11-11 | v1.0 | 功能码下拉显示本地化名称（01 读线圈 / 03 读保持寄存器 / 06/16 写保持寄存器 等六项，中英资源齐备）；新增 FunctionCodeDisplayConverter 与三处 ComboBox ItemTemplate |
| 2026-11-11 | v1.1 | 修复 DataGrid 数据不显示：App 缺少 DataGrid 主题样式（Avalonia 11 起 DataGrid 样式拆分至独立包），App.axaml 补 StyleInclude（avares://Avalonia.Controls.DataGrid/Themes/Fluent.xaml）；影响轮询监视四区表格与手动读取结果表 |
| 2026-11-11 | v1.2 | 轮询监视重构：移除四区 Tab，结果统一单表格显示并新增区类型列（线圈/离散输入/保持寄存器/输入寄存器，随轮询功能码锁定）；各区域高度固定（读取表 240、轮询表 260，行多内部滚动）；页级 ScrollViewer 兜底；轮询状态行与按钮分行消除重叠 |
| 2026-11-11 | v1.3 | ConnectionView 布局二次重构：移除页级 ScrollViewer（页面整体不滚动）；标题/参数卡固定高，读写区与轮询区等比分割（*/*）弹性自适应窗口；两卡内 DataGrid 弹性填满并内部滚动；写入卡底部对齐 |
| 2026-11-11 | v1.4 | 修复轮询表格溢出：四卡片 ClipToBounds 裁剪溢出绘制；主窗口固定默认尺寸 1100×720 与最小尺寸 960×600，防止窗口过矮挤压等比行；轮询配置行标签垂直居中确认 |















