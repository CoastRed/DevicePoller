# DevicePoller 产品需求文档（PRD）

| 项 | 内容 |
|----|------|
| 文档状态 | 活文档（Living Document），随决策持续更新 |
| 当前版本 | v2.0（2026-12-26 按代码现状修订） |
| 产品名称 | DevicePoller |
| 目标框架 | .NET 10（LTS）/ Avalonia 12.1.4 |
| 适用范围 | DevicePoller 全部工程与衍生文档 |

**文档索引**

| 文档 | 内容 | 编号 |
|---|---|---|
| 本文档 | 产品总纲、Modbus 与工程能力、架构与决策 | FR-100 |
| [`网络Socket调试功能计划书.md`](网络Socket调试功能计划书.md) | 网络调试 | FR-200 |
| [`串口调试功能PRD.md`](串口调试功能PRD.md) | 串口调试 | FR-300 |
| [`移动端适配PRD.md`](移动端适配PRD.md) | 平板 / 手机适配 | FR-400 |
| [`后续功能PRD.md`](后续功能PRD.md) | 可靠性收口与后续功能 | FR-500 |

---

## 1. 产品概述

### 1.1 一句话定位

面向全球工控工程师的跨平台联调调试工具：Modbus（TCP / RTU）主从联调与点位监控、网络（TCP / UDP）与串口调试，后续扩展更多硬件与协议，远期引入 AI 辅助功能。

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

1. 前期：免费使用。代码与发布产物现托管于 GitHub **公开**仓库 `CoastRed/DevicePoller`（自动更新依赖匿名下载 Release）；仓库内暂无 `LICENSE`。原定的“闭源”与现状不一致，见 R-07
2. 中期：扩展硬件控制（传感器等），保持免费引流
3. 远期：商业化（付费版本 / 增值功能），预留授权体系

### 1.5 品牌基调

- Slogan 预案：DevicePoller — Poll your devices, hear them talk
- 界面默认简体中文，已提供英文；全量文案走 resx 资源

---

## 2. 现状：解决方案结构

```text
DevicePoller/                        # 解决方案根（DevicePoller.slnx）
├── DevicePoller.Core/               # 通讯与业务核心（平台无关，禁止引用 UI / Avalonia）
│   ├── Abstractions/                #   协议抽象：IProtocolClient、IProtocolClientFactory
│   ├── Client/                      #   客户端装饰器（断线重连 / 通讯日志）与类型化读写扩展
│   ├── Modbus/                      #   FluentModbus 封装：主站客户端、值编解码、从站模拟（Simulator/）
│   ├── Serial/  Socket/             #   串口 / 网络会话抽象与实现
│   ├── Messaging/                   #   收发编码、校验 / 结束符、脚本匹配（网络与串口共享）
│   ├── Configuration/               #   工程模型、SQLite / JSON 存储、用户数据目录
│   └── Logging/                     #   日志限流
├── DevicePoller/                    # UI + ViewModel 主库（程序集 DevicePoller.App）
│   ├── Services/                    #   组合根、对话框 / Toast / 主题 / 更新抽象、轮询循环
│   ├── ViewModels/  Views/          #   按功能分子目录、一类型一文件；移动端按信息结构分叉 View
│   ├── Behaviors/  Styles/  Themes/
│   └── Localization/  Navigation/
├── DevicePoller.Core.Tests/         # xUnit 单元测试（含 ViewModel 与样式作用域守卫）
├── DevicePoller.RenderingTests/     # Avalonia.Headless 页面离屏渲染快照
├── DevicePoller.Desktop/            # Windows / Linux / macOS 启动壳（含自动更新实现）
├── DevicePoller.Android/  .iOS/     # 移动端启动壳
└── DevicePoller.Browser/            # WASM 启动壳（实验性）
```

关键事实：

| 项 | 值 |
|----|----|
| 版本号 | 0.1.0（`Directory.Build.props`） |
| Avalonia | 12.1.4（CPM 统一版本），主题 Semi.Avalonia |
| CommunityToolkit.Mvvm | 8.4.2 |
| 主项目 TFM | net10.0，Nullable=enable，LangVersion=latest |
| 移动端 | 已按桌面 / 平板 / 手机分档适配（见移动端 PRD） |
| Browser | 无原生 TCP 与串口能力，隐藏通信调试分组，工程存储回退 JSON；实验性 |

分层纪律：

1. `DevicePoller.Core` 禁止引用任何 UI / Avalonia 程序集，保证移动端与未来商业化整体复用
2. UI 与 ViewModel 走 MVVM：View 不含业务逻辑
3. 外部通讯依赖经接口注入，可 Mock 可替换

---

## 3. 功能需求

### 3.1 一期（FR-100 系列，已交付）

下表按当前实现描述。

| 编号 | 功能 | 现状描述 |
|------|------|----------|
| FR-101 | 连接管理 | 新建 / 编辑 / 删除连接，支持分组与筛选；Modbus TCP（地址、端口、超时）与 Modbus RTU（串口、波特率、校验位、停止位、超时；数据位固定不可配）；字序 ABCD / BADC / CDAB / DCBA；从站号在读写面板与点位上指定；多连接并行。状态指示区分已连接 / 未连接，连接中与失败以文案呈现。删除连接需确认并级联删除监控点位，改名同步监控引用 |
| FR-102 | 手动读写 | 读 01 / 02 / 03 / 04，写单个 / 多个线圈与保持寄存器；数据类型 Bool、16 / 32 / 64 位整数、Float32 / Float64；结果含值与十六进制；失败显示原因 |
| FR-103 | 轮询监视 | 每连接一份点位列表（功能码、从站号、地址、数据类型）加轮询周期（不低于 50 ms）；批量添加；结果在单一表格中实时刷新 |
| FR-104 | 通讯日志 | 应用层日志：功能码、从站、地址、数量、耗时、异常，值的十六进制可选；成功记 Debug，失败记 Warning 并限流。按天滚动、单文件上限 50 MB、保留 14 个。不记录原始 MBAP / RTU 帧，界面内无通讯记录查看（见 FR-504） |
| FR-105 | 工程配置持久化 | 一个 SQLite 数据库（`DevicePoller.db`）即一个工程，包含连接、监控、脚本、模拟器、网络与串口会话及语言 / 日志 / 主题 / 更新设置；顶层实体按行存储、嵌套细节以 JSON 负荷保存；数据库为空时导入旧版 JSON 工程文件（原文件保留）。浏览器端用 JSON 文件。已知缺口：连接页轮询点位变更不即时保存（见 FR-500.1）；界面无导入导出（见 FR-502） |
| FR-106 | 从站模拟器 | 多个虚拟 PLC 并行（TCP / RTU），类型化数据点位与手动编辑值；随机变化（范围 / 给定值）、触发式写入与延时流程、值表达式、一键写入脚本 |
| FR-107 | 日志等级动态调整 | 设置页修改后经 `LoggingLevelSwitch` 即时生效，写入工程数据库，重启保留 |
| FR-108 | 点位监控 | 跨连接分组监控，点位名称与标签、搜索与标签筛选、行内写值与单点读取、一键写入脚本 |

### 3.2 原二期规划的进展

| 原规划项 | 状态 |
|---|---|
| 从站模拟数据变化脚本 | 已交付随机变化与触发流程；按时间递增、正弦等波形未做 |
| 安装器 / 自动更新 | 已交付（Velopack，见 [`发布与CICD.md`](发布与CICD.md)） |
| 国际化（中 / 英） | 已交付 |
| 网络调试 | 已交付（FR-200） |
| 串口调试 | 已交付（FR-300） |
| 移动端适配 | 主体已交付；脚本编辑与收尾验收未完成（FR-400） |
| 数据录制、寄存器曲线、历史数据查询 | 未做，并入 FR-508（回放未立项） |
| 多从站批量扫描 | 未做，并入 FR-507 |
| 品牌协议扩展（S7 / MC / Fins） | 未做，见 FR-509 |
| 自动化测试用例编排（导入、断言、报告） | 未做，未排期 |

### 3.3 远期（AI 功能预留）

- 名字已留空间：Poller 本身不锁功能边界，AI 能力以助手形态叠加（如“AI 解释报文异常”“AI 推测寄存器含义”“AI 生成轮询方案”）
- 架构要求：通讯层与 UI 层解耦（已满足），AI 模块以独立服务注入，不侵入 Core 协议层

---

## 4. 非功能需求（NFR）

| 编号 | 类别 | 需求 |
|------|------|------|
| NFR-01 | 跨平台 | 桌面发布 win-x64、linux-x64、osx-x64、osx-arm64；Windows 为开发与验收优先；CI 在 Ubuntu 与 Windows 构建测试，并打包 Android、iOS、浏览器端 |
| NFR-02 | 移动端策略 | 移动端隐藏串口调试入口，PLC 连接仅提供 TCP；Core 层不做界面层面的平台判断 |
| NFR-03 | MVVM 纪律 | ViewModel 全平台一份，View 不含业务逻辑；信息结构不同时才新增移动 View（见 `AGENTS.md` 第六节） |
| NFR-04 | 国际化 | 所有 UI 文案走 resx 资源，禁止硬编码；简体中文为默认语言 |
| NFR-05 | 可测试性 | Core 与 ViewModel 有单元测试；页面有离屏渲染快照；外部依赖接口化 |
| NFR-06 | 可观测性 | 通讯日志分级（FR-104）；异常不静默吞掉；结构化日志消息模板 |
| NFR-07 | 分发 | 桌面端 Native AOT 发布，经 Velopack 打包安装包、便携包与增量更新；Android APK / AAB、iOS IPA、浏览器端 zip 随同一 Release |
| NFR-08 | 编码规范 | 遵循仓库 `AGENTS.md`：文件范围命名空间、可空引用类型、分部属性、`#region` 中文分组、禁止 .Result / .Wait()（轮询停止处现存同步等待，见 FR-500.3）、xUnit 内置 Assert |

---

## 5. 技术架构

### 5.1 技术栈

| 层 | 选型 | 说明 |
|----|------|------|
| UI 框架 | Avalonia 12.1.4 + Semi.Avalonia | 浅色 / 深色 / 跟随系统；DiagnosticsSupport 仅 Debug |
| MVVM | CommunityToolkit.Mvvm 8.4.2 | 源代码生成器 |
| DI | Microsoft.Extensions.DependencyInjection | 组合根 `Services/ServiceRegistration` |
| Modbus | FluentModbus 5.3.2（MIT） | TCP / RTU 主从双端；当前用同步 API |
| 网络调试 | TouchSocket 4.3.11（Apache 2.0） | TCP 服务端 / 客户端、UDP |
| 串口 | System.IO.Ports 10.0.0 | Modbus RTU 与串口调试；移动端隐藏 |
| 日志 | Serilog + Serilog.Sinks.File | LoggingLevelSwitch 动态等级 |
| 配置 | Microsoft.Data.Sqlite + System.Text.Json 源生成 | 见 ADR-10 |
| 多语言 | ResXLocalization.Avalonia | 运行时切换 |
| 自动更新 | Velopack 1.2.161 | 桌面端 |
| 测试 | xUnit、Avalonia.Headless + Skia | 内置 Assert |

### 5.2 核心抽象

```csharp
public interface IProtocolClient : IDisposable
{
    void Connect();
    void Disconnect();
    bool IsConnected { get; }
    bool[] ReadCoils(byte slaveId, ushort start, ushort count);
    bool[] ReadDiscreteInputs(byte slaveId, ushort start, ushort count);
    ushort[] ReadHoldingRegisters(byte slaveId, ushort start, ushort count, int blockRegisters = 0);
    ushort[] ReadInputRegisters(byte slaveId, ushort start, ushort count, int blockRegisters = 0);
    void WriteSingleCoil(byte slaveId, ushort start, bool value);
    void WriteMultipleCoils(byte slaveId, ushort start, bool[] values);
    void WriteSingleRegister(byte slaveId, ushort start, ushort value);
    void WriteMultipleRegisters(byte slaveId, ushort start, ushort[] values, int blockRegisters = 0);
}
```

设计要点：

1. 接口为同步语义，实现不保证线程安全；经 `ResilientProtocolClient` 串行化与断线重连，上层用 Async 扩展在线程池调用，禁止在 UI 线程直接调用
2. 线圈读取返回位打包字节（LSB 在前），Core 内解包为布尔数组
3. `blockRegisters > 0` 时实现层按连接字序以块为单位重排
4. 接口以从站号、线圈、寄存器为参数，实际是 Modbus 语义；接入其它协议前需要重新抽象（FR-509）
5. 轮询循环目前位于 App 层（`Services/PollingLoopRunner`），下沉 Core 见 FR-501
6. 从站模拟器走 FluentModbus 的 Server 端 API，独立于客户端抽象

### 5.3 数据流

```text
UI(Views) ⇄ ViewModel(CommunityToolkit) ⇄ Core（IProtocolClient / 串口与网络会话 / 模拟器 / 配置）
                                              │
                                              ├─ FluentModbus（TCP / RTU）
                                              ├─ System.IO.Ports（串口）
                                              ├─ TouchSocket（TCP / UDP）
                                              ├─ SQLite（工程存储）
                                              └─ Serilog（文件日志）
```

---

## 6. 关键决策记录（ADR 摘要）

ADR-11～20 见移动端适配 PRD。

| 编号 | 决策 | 理由 | 备注 |
|------|------|------|------|
| ADR-01 | 通讯库选 FluentModbus | MIT、异步 API、TCP/RTU 主从双端、纯托管跨平台、活跃维护 | NModbus 为备选（案例多但偏同步） |
| ADR-02 | 不引入 FluentAssertions | v8 起商用收费，与商业路线冲突 | 用 xUnit 内置 Assert |
| ADR-03 | 日志用 Serilog | LoggingLevelSwitch 一等公民支持动态等级；滚动文件成熟 | 等级持久化于工程数据库，界面改等级即时生效 |
| ADR-04 | 一期不引入数据库 | JSON 工程配置透明可分享，符合工控习惯 | 已由 ADR-10 取代；可分享性由 FR-502 补回 |
| ADR-05 | 多连接第一天就设计 | 多设备联调是常态，后期补会伤架构 | |
| ADR-06 | RTU 移动端用能力检测 | System.IO.Ports 不支持 Android/iOS；Core 平台无关 | UI 入口处隐藏，不编译剔除 |
| ADR-07 | macOS 包走 GitHub Actions | 开发机为 Windows，无本地 macOS 构建 | 同时用于 iOS；产物未做签名与公证 |
| ADR-08 | 保留模板 Browser 端 | 模板自带；无串口能力，定位实验性 | 不投入功能，CI 与 Release 照常打包 |
| ADR-09 | 依赖引入纪律 | 任何新 NuGet 包引入前须经确认 | CPM：版本一律登记 `Directory.Packages.props` |
| ADR-10 | 工程配置持久化改为 SQLite | 原子写入抗损坏、单文件跨平台、后续可扩展查询；原生库覆盖 Windows / Linux / macOS / Android / iOS 且兼容 Native AOT | 浏览器端回退 JSON 存储（ADR-08） |

---

## 7. 里程碑

| 里程碑 | 内容 | 状态 |
|--------|------|------|
| M0 | 模板脚手架 + 本 PRD | 已完成 |
| M1 | Core 工程 + IProtocolClient 抽象 + FluentModbus 封装 + 单元测试 | 已完成 |
| M2 | 连接管理 + 手动读写 UI | 已完成 |
| M3 | 轮询监视 + 通讯日志 + 工程配置 + 从站模拟器 | 已完成 |
| M4 | 三平台构建 + resx 文案迁移 + 打包脚本 | 已完成 |
| 二期 | 网络调试、串口调试、移动端、自动更新 | 见 3.2；各子文档维护各自里程碑 |
| 下一步 | 可靠性收口与后续功能 | 见后续功能 PRD（N1～N5） |

---

## 8. 风险与开放问题

| 编号 | 风险/问题 | 状态 | 应对 |
|------|-----------|------|------|
| R-01 | 模板含 Browser 端，串口不可用 | 已决策（ADR-08） | 保持实验性 |
| R-02 | iOS 构建需 macOS | 已解决 | GitHub Actions macOS Runner |
| R-03 | Serilog 与 CPM 版本登记 | 已关闭 | 版本已登记 |
| R-04 | 工程配置向后兼容 | 已关闭 | 结构版本号 + 加载时归一化迁移 |
| R-05 | ViewLocator 与裁剪（AOT）兼容 | 已关闭 | 显式泛型注册；CI 有 AOT / 裁剪警告门禁 |
| R-06 | FluentModbus RTU 在 Linux 串口行为差异 | 开放 | 尚无 Linux 实机串口验证记录 |
| R-07 | 仓库公开、无 LICENSE，与“闭源”路线不一致 | 开放 | 见后续功能 PRD Q-01 |
| R-08 | macOS 包未签名公证 | 开放 | 首次打开需在系统设置中放行 |

---

## 附录 A：信息架构

```text
主窗口（桌面 / 平板为汉堡侧栏，手机为顶栏 + 底部 Tab）
├── PLC
│   ├── PLC客户端管理（连接列表 → 读取 / 写入 / 轮询监视）
│   ├── PLC点位监控（分组监控、写值、一键写入脚本）
│   └── PLC模拟器（虚拟 PLC、数据点位、点位脚本、一键写入脚本）
├── 通信调试（浏览器端隐藏）
│   ├── 网络调试（TCP 服务端 / 客户端、UDP）
│   └── 串口调试（移动端隐藏）
└── 设置（语言、主题、日志、更新）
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

2026-11-11 及之前的版本号按当时记录保留（同日存在重号）。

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
| 2026-12-26 | v2.0 | 按代码现状修订：产品定位补充网络 / 串口调试与点位监控；解决方案结构、技术栈、核心接口改为现状；FR-101～107 按实现描述并新增 FR-108；原二期清单标注进展；里程碑与风险更新状态；移除变更记录中的重复行；新增文档索引与后续功能 PRD（FR-500） |
