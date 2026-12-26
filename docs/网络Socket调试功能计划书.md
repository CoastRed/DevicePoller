# 网络Socket调试功能计划书

| 项 | 内容 |
|----|------|
| 文档状态 | 一期主体已交付；2026-12-26 按代码核对，差异见第 0 节（第 1～7 节保留立项时的原文） |
| 编写日期 | 2026-12-04 |
| 适用范围 | DevicePoller 全部工程 |
| 关联文档 | docs/PRD.md、docs/PLC地址区与Modbus协议详解.md、docs/模拟PLC联调指南.md |

---

## 0. 实现状态（2026-12-26 按代码核对）

**已交付**：FR-201～FR-210；原二期的 FR-212 自动应答（并扩展为手动 / 定时 / 自动回复三类脚本）。另有附加校验与结束符、UTF-8 / ASCII / GBK 编码、发送文件、实时落盘（`.bin` 为原始接收流，其余为文本），移动端可用。

**未交付**：FR-211 组播 / 广播、FR-213 SSL/TLS、FR-214 WebSocket、FR-215 流量统计；2.3 远期各项。

**与原方案不一致之处**：

| 原方案 | 现状 |
|---|---|
| 独立的「网络调试」一级分组 | 「通信调试」分组下的「网络调试」，与串口调试并列 |
| 会话保存在工程 JSON | 工程数据库 `socket_sessions` 表 |
| 配置字段 `LocalHost/LocalPort/RemoteHost/RemotePort` | TCP 用 `Host/Port`；UDP 用原四个字段；本机为回环而目标在其它主机时改绑 `0.0.0.0` |
| `Core/Socket/SocketDataEncoder` | `Core/Messaging/MessageDataEncoder`（与串口共享） |
| `ViewModels/SocketMessageViewModel` | `ViewModels/Socket/SocketLogEntry` 等，按功能子目录存放 |
| TouchSocket 版本待定 | 4.3.11 |

---

## 1. 背景与目标

### 1.1 现状

DevicePoller 目前以 Modbus TCP/RTU 主从联调为核心能力，通过 `IProtocolClient` 协议中立抽象预留了 S7、MC、FINS 等扩展点。现有 UI 分为「PLC 客户端 / PLC 模拟器 / PLC 点位监控 / 设置」四个一级目的地。

### 1.2 市场对标（基于前期调研）

对标 NetAssist、SocketTool、NetAssistant、Hercules、Packet Sender、SSCOM 等主流工具，Socket 调试软件的通用功能集为：

| 能力维度 | 说明 |
|---------|------|
| 协议覆盖 | TCP Server / TCP Client / UDP 为标配；UDP 组播/广播、MQTT、SSL/TLS 为加分项 |
| 编码支持 | ASCII + HEX 双模式收发与显示 |
| 发送能力 | 单次发送、定时发送、循环发送、多条预定义消息管理 |
| 应答能力 | 手动应答 + 自动应答规则 |
| 可观测性 | 时间戳、日志保存（数据/日志文件）、流量统计、连接状态 |
| 扩展性 | 脚本编程（SocketTool 用 JS）、压力测试（NetAssistant 亮点） |

### 1.3 产品目标

1. 在 DevicePoller 中补齐通用网络 Socket 调试能力，从「Modbus 专用」扩展到「Modbus + 通用 Socket」双轨
2. 保持现有 Modbus 功能不动，Socket 调试作为独立模块并行演进
3. 功能优先级遵循「先覆盖 NetAssist 基础功能集，再追赶 SocketTool 高级功能」

### 1.4 非目标（明确不做）

- 不做完整协议栈解析（Wireshark 级别的深度包解析）
- 不做浏览器端 TCP/UDP 监听（Browser WASM 沙箱不支持）
- 一期不做压力测试与脚本编程（远期评估）

---

## 2. 功能规划

### 2.1 一期 MVP（对齐 NetAssist 基础功能集）

| 编号 | 功能 | 需求描述 |
|------|------|---------|
| FR-201 | 会话管理 | 新建/编辑/删除调试会话；支持 TCP Server、TCP Client、UDP 三种类型；多会话并行，各自独立运行 |
| FR-202 | TCP Server | 监听指定端口；显示已连接客户端列表；可切换当前交互客户端 |
| FR-203 | TCP Client | 连接指定远端地址与端口；断线提示 |
| FR-204 | UDP 会话 | 绑定本地端口收发；可指定远端地址发送 |
| FR-205 | 收发编码 | ASCII 与 HEX 双模式发送与显示，可切换 |
| FR-206 | 发送辅助 | 单次发送；多条预定义消息（名称+内容+编码）；定时发送（可设周期ms，可启停） |
| FR-207 | 接收区 | 时间戳 + 方向（收/发）+ 内容；内容可切换 HEX/ASCII 显示；可清空 |
| FR-208 | 日志保存 | 接收数据保存到文件，支持「数据文件」「日志文件」两种格式 |
| FR-209 | 会话持久化 | 会话配置（类型、地址、端口、编码、定时发送项、预定义消息）保存于工程 JSON |
| FR-210 | 多语言 | 所有 UI 文案走 resx（Strings.resx / Strings.en.resx），禁止硬编码 |

### 2.2 二期（对齐 SocketTool / Packet Sender 高级功能）

| 编号 | 功能 | 说明 |
|------|------|------|
| FR-211 | UDP 组播/广播 | 加入组播组收发；支持广播地址发送 |
| FR-212 | 自动应答 | 规则表（匹配内容 + 回复内容），命中自动回复 |
| FR-213 | SSL/TLS | TCP Client/Server 支持 TLS（TouchSocket 原生支持） |
| FR-214 | WebSocket | 客户端与服务端（TouchSocket 原生支持） |
| FR-215 | 流量统计 | 收发字节数、包数、速率显示 |

### 2.3 远期（差异化）

- 压力测试（对齐 NetAssistant 亮点）
- 脚本编程（参考 SocketTool 的 JS 二次开发）
- 与 Modbus 联动（如把 Socket 抓到的 MBAP 帧直接重放为 Modbus 请求）
- AI 辅助报文解读（与 PRD 远期 AI 方向衔接）

---

## 3. 技术方案

### 3.1 TouchSocket 选型评估

| 维度 | 结论 | 依据 |
|------|------|------|
| 许可 | ✅ Apache License 2.0，商用免费 | GitHub 官方 LICENSE 与 README 明确声明 |
| 版本边界 | ✅ 基础 TCP/UDP/SSL 组件全部开源版支持，无需 Pro 版 | 官方「Pro 相关」文档明确列出边界 |
| 协议覆盖 | ✅ TCP / UDP / SSL / WebSocket / HTTP / MQTT / Modbus / 串口 / 命名管道 | 官方功能导图 |
| .NET 兼容 | ✅ 支持 .NET Framework 4.6.2+ 及 .NET 10 | NuGet 与官方说明 |
| 生态 | ✅ Gitee GVP、NuGet 活跃、文档齐全（touchsocket.net） | 官方与社区资料 |
| 粘包/分包 | ✅ 框架内建适配器机制，简化原始字节流处理 | 官方文档 |
| 版本演进风险 | ⚠️ v3 → v4 有 breaking change，需锁定具体版本 | 官方升级说明 |
| WASM 支持 | ❌ 浏览器沙箱限制，Browser 端不启用 | PRD 中 Browser 本就定位为实验性 |
| 移动端支持 | ⚠️ Android/iOS 理论可用，需验证 | 需在实施前实测 |

**结论：推荐引入 TouchSocket 作为 Socket 调试模块的底层通信库**，替代直接使用 `System.Net.Sockets` 基础库，理由：

1. 统一封装 TCP Server/Client、UDP、SSL、WebSocket，后续扩展 WebSocket/SSL 无需换库
2. 内建粘包/分包、重连、心跳等工业场景常见需求，与 DevicePoller 工控定位吻合
3. 与 FluentModbus 类似，均以「通信库 + Core 封装隔离」的模式引入，架构一致性好
4. Apache 2.0 许可与项目商业化路线兼容

**版本策略**：锁定 `TouchSocket` NuGet 包的具体稳定版本（建议 4.x 最新稳定版），通过 CPM（`Directory.Packages.props`）集中管理；升级前完整回归。

### 3.2 架构分层

`IProtocolClient` 是 Modbus 语义的抽象（寄存器/线圈读写），Socket 调试是原始字节流语义，**不塞入 `IProtocolClient`**。在 Core 层新增独立抽象，与 `IProtocolClient` 平行。

```text
DevicePoller/
├── DevicePoller.Core/
│   ├── Abstractions/                  # IProtocolClient（不动）
│   ├── Modbus/                        # FluentModbus 封装（不动）
│   ├── Socket/                        # 【新增】Socket 调试模块
│   │   ├── ISocketSession.cs          # 会话抽象：启动/停止/发送/接收事件
│   │   ├── ISocketSessionFactory.cs   # 会话工厂抽象
│   │   ├── SocketSessionSettings.cs   # 会话配置（类型/地址/端口/编码）
│   │   ├── TouchSocket/               # TouchSocket 具体实现
│   │   │   ├── TouchSocketTcpServerSession.cs
│   │   │   ├── TouchSocketTcpClientSession.cs
│   │   │   └── TouchSocketUdpSession.cs
│   │   └── SocketDataEncoder.cs       # ASCII/HEX 编解码辅助
│   └── Configuration/                 # PollerProject 扩展 SocketSessions
├── DevicePoller/
│   ├── ViewModels/
│   │   ├── SocketDebugViewModel.cs    # 【新增】网络调试页主 ViewModel
│   │   ├── SocketSessionViewModel.cs  # 【新增】单个会话 ViewModel
│   │   └── SocketMessageViewModel.cs  # 【新增】接收/发送行 ViewModel
│   ├── Views/
│   │   └── SocketDebugView.axaml      # 【新增】网络调试页视图
│   └── Localization/                  # Strings.resx / Strings.en.resx 增加词条
└── DevicePoller.Core.Tests/
    └── Socket/                        # 【新增】Socket 模块单元测试
```

### 3.3 Core 抽象草案

```csharp
// 会话类型
public enum SocketSessionKind
{
    TcpServer,
    TcpClient,
    Udp,
}

// 会话配置（持久化于工程 JSON）
public sealed record SocketSessionSettings
{
    public SocketSessionKind Kind { get; init; } = SocketSessionKind.TcpClient;
    public string LocalHost { get; init; } = "127.0.0.1";
    public int LocalPort { get; init; } = 9000;
    public string RemoteHost { get; init; } = "127.0.0.1";
    public int RemotePort { get; init; } = 9000;
    public bool UseHex { get; init; }
    public int SendIntervalMilliseconds { get; init; } = 1000;
}

// 会话抽象：与 IProtocolClient 平行，语义为原始字节流收发
public interface ISocketSession : IDisposable
{
    SocketSessionKind Kind { get; }
    bool IsRunning { get; }
    event EventHandler<SocketDataReceivedEventArgs>? DataReceived;
    event EventHandler<SessionStateChangedEventArgs>? StateChanged;
    void Start();
    void Stop();
    void Send(byte[] payload);
}

// 数据接收事件参数
public sealed class SocketDataReceivedEventArgs : EventArgs
{
    public required byte[] Payload { get; init; }
    public string? RemoteEndPoint { get; init; }
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.Now;
}
```

设计要点：

1. `ISocketSession` 为异步语义（TouchSocket 本身异步），与 `IProtocolClient` 的同步语义不同，不共用
2. TouchSocket 类型全部隔离在 `Core/Socket/TouchSocket/` 下，与 FluentModbus 的隔离策略一致
3. UI 层只依赖 `ISocketSession` / `ISocketSessionFactory`，可 Mock 可替换
4. 接收数据通过事件推给 ViewModel，由 ViewModel 调度回 UI 线程（`Dispatcher.UIThread.Post`）

### 3.4 UI 集成

1. **导航结构**：MainViewModel 的 `NavigationGroups` 新增「网络调试」分组，内含「Socket 调试」一级目的地（SocketDebugViewModel）
2. **页面布局**：左侧会话列表（新建/删除/分组筛选，对齐 PLC 客户端页），右侧选中会话的工作区（连接控制 + 发送区 + 接收区 + 定时/预定义发送面板）
3. **主题**：沿用 Semi.Avalonia，控件选型对齐现有页面风格
4. **多语言**：新增词条以 `Socket_` 前缀命名，添加到 `LocalizationEnumKeys` 如涉及枚举

### 3.5 工程持久化扩展

`PollerProject` 增加字段：

```json
{
  "SocketSessions": [
    {
      "Name": "TCP 联调 1",
      "Group": "",
      "Settings": {
        "Kind": "TcpClient",
        "LocalHost": "127.0.0.1",
        "LocalPort": 9000,
        "RemoteHost": "192.168.1.100",
        "RemotePort": 8000,
        "UseHex": true,
        "SendIntervalMilliseconds": 1000
      },
      "PresetMessages": [
        { "Name": "读寄存器", "Content": "01 03 00 00 00 0A", "UseHex": true }
      ]
    }
  ]
}
```

版本策略：旧工程文件无 `SocketSessions` 字段时反序列化为空集合，保持向后兼容（JSON 反序列化默认行为即可）。

### 3.6 日志与可观测性

1. 复用现有 Serilog 基础设施，新增 logger 分类 `"DevicePoller.Socket"`
2. 会话启动/停止/连接断开/收发异常记录 Information/Warning/Error
3. 原始收发报文可选记录 HEX（参考 FR-104 的 HexValuesEnabled 思路，作为会话独立开关）

---

## 4. 实施计划

### M1：Core 层封装（预计 3~5 工作日）

1. 引入 TouchSocket NuGet 包，锁定版本，更新 `Directory.Packages.props`
2. 定义 `ISocketSession` / `ISocketSessionFactory` / `SocketSessionSettings`
3. 实现 `TouchSocketTcpClientSession` / `TouchSocketTcpServerSession` / `TouchSocketUdpSession`
4. `SocketDataEncoder`：ASCII/HEX 互转
5. `PollerProject` 扩展 `SocketSessions` 字段
6. 单元测试：
   - `SocketDataEncoderTests`：HEX ↔ 字节、ASCII ↔ 字节
   - `TouchSocketSessionTests`：本机回环 TCP/UDP 收发
   - `PollerProjectStoreTests`：扩展字段序列化/反序列化

### M2：ViewModel 层（预计 3~4 工作日）

1. `SocketSessionViewModel`：单会话状态机（未启动/启动中/运行中/异常）、发送队列、接收缓冲
2. `SocketDebugViewModel`：会话列表管理、选中切换、筛选、多语言刷新
3. 定时发送调度（复用 `PollingLoopRunner` 模式）
4. 单元测试：仿照 `PlcClientViewModelTests` 覆盖核心交互

### M3：UI 层与集成（预计 3~4 工作日）

1. `SocketDebugView.axaml`：布局 + 样式 + 主题
2. 多语言词条（`Strings.resx` / `Strings.en.resx`）
3. MainViewModel 导航接入
4. DI 注册（App.axaml.cs 的 ServiceCollection）

### M4：端到端验证与打磨（预计 2~3 工作日）

1. 桌面端（Windows）全功能回归
2. 与 NetAssist 对打测试（DevicePoller 作 TCP Client ↔ NetAssist 作 TCP Server 等）
3. 与内置 Modbus 模拟器联调
4. Linux/macOS 构建冒烟
5. Android/iOS TouchSocket 兼容性验证（阻塞项，若不可用则在移动端隐藏该模块）
6. Browser 端隐藏「网络调试」入口（能力检测）

**总排期：约 11~16 工作日**（按单人全职估算）

---

## 5. 风险与应对

| 风险 | 等级 | 应对 |
|------|------|------|
| TouchSocket 版本升级破坏 API | 中 | 锁定具体版本；重大升级前完整回归测试 |
| Browser WASM 沙箱不支持 TCP/UDP | 高 | 明确不做；Browser 端隐藏入口（能力检测） |
| 移动端 TouchSocket 兼容性未知 | 中 | M4 单独验证；不可用则移动端隐藏 |
| 粘包/分包策略复杂 | 低 | 一期不做协议适配（原样字节流），二期引入适配器机制 |
| 竞品功能差异大导致需求蔓延 | 中 | 严格按 FR-201~FR-210 一期边界，二期单独立项 |
| 与现有 Modbus 功能冲突 | 低 | Socket 模块完全独立，不触碰 Modbus 代码路径 |

---

## 6. 验证策略

1. **单元测试**（DevicePoller.Core.Tests）：
   - 编解码正确性
   - 会话启动/停止/收发
   - 配置序列化/反序列化
   - ViewModel 核心交互
2. **集成验证**：
   - DevicePoller ↔ NetAssist 互收发
   - DevicePoller TCP Server ↔ DevicePoller TCP Client 自环
   - 与内置 Modbus 模拟器同工程并行运行
3. **构建命令**（遵循仓库验证约定）：
   ```shell
   dotnet build ./DevicePoller.Desktop/DevicePoller.Desktop.csproj
   dotnet test ./DevicePoller.Core.Tests/DevicePoller.Core.Tests.csproj
   dotnet build ./DevicePoller.Browser/DevicePoller.Browser.csproj
   ```
4. **验收标准**：
   - 一期 FR-201~FR-210 全部实现
   - `dotnet build` + `dotnet test` 全绿
   - 现有 Modbus 功能零回归

---

## 7. 决策请求

需要项目 owner 确认的事项：

| 决策项 | 建议方案 | 备选 |
|--------|---------|------|
| 是否引入 TouchSocket | 引入（Apache 2.0，商用免费，架构一致性好） | 直接使用 System.Net.Sockets（开发量大，扩展 WebSocket/SSL 需换库） |
| 版本策略 | 锁定 4.x 最新稳定版 | 跟随最新版（风险较高） |
| UI 布局 | 新增「网络调试」一级分组 | 并入 PLC 分组（语义不符） |
| 移动端策略 | M4 验证后再决定 | 一期仅桌面端 |
| 一期范围 | FR-201~FR-210 | 包含组播/自动应答（范围扩大） |

---

## 8. 附录

### 8.1 竞品功能对比（参考）

| 功能 | NetAssist | SocketTool | NetAssistant | Hercules | Packet Sender |
|------|-----------|------------|--------------|----------|---------------|
| TCP Server | ✅ | ✅ | ✅ | ✅ | ✅ |
| TCP Client | ✅ | ✅ | ✅ | ✅ | ✅ |
| UDP | ✅ | ✅ | ✅ | ✅ | ✅ |
| UDP 组播/广播 | ✅ | ✅ | ✅ | - | - |
| MQTT | ✅ | - | - | - | - |
| SSL/TLS | - | - | - | - | ✅ |
| HEX 编码 | ✅ | ✅ | ✅ | - | ✅ |
| 定时发送 | ✅ | - | ✅ | - | ✅ |
| 自动应答 | ✅ | - | ✅ | - | - |
| 脚本编程 | - | ✅(JS) | - | - | - |
| 压力测试 | - | - | ✅ | - | ✅ |
| 日志保存 | ✅ | - | ✅ | - | ✅ |
| 免安装 | ✅ | ✅ | ✅ | ✅ | - |

### 8.2 参考资料

- TouchSocket 官方文档：https://touchsocket.net
- TouchSocket GitHub：https://github.com/RRQM/TouchSocket（Apache License 2.0）
- TouchSocket NuGet：https://www.nuget.org/packages/TouchSocket
- NetAssist：https://www.cmsoft.cn/resource/102.html
- NetAssistant（Rust）：https://blog.csdn.net/qq_43635580/article/details/159961571
- Hercules：https://www.hw-group.com/software/hercules-setup-utility
- Packet Sender：https://packetsender.com
