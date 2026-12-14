# DevicePoller 串口调试功能产品需求文档（PRD）

| 项 | 内容 |
|----|------|
| 文档状态 | 已评审定案（v1.1，待进入技术实施） |
| 当前版本 | v1.1 |
| 所属产品 | DevicePoller（.NET 10 / Avalonia 12.1.4） |
| 需求编号 | FR-300 系列（接续 FR-100 Modbus、FR-200 Socket） |
| 目标平台 | Windows / Linux / macOS（Desktop 全功能；Browser / 移动端一期隐藏串口入口） |
| 关联文档 | `docs/PRD.md`、`docs/网络Socket调试功能计划书.md` |

---

## 1. 背景与目标

### 1.1 业务背景

DevicePoller 当前已完成 **PLC 调试（Modbus TCP/RTU 主站、点位监控、从站模拟器）** 与 **网络调试（TCP Server/Client、UDP、快捷指令/定时/自动回复脚本）** 两大核心模块。但在实际工控与嵌入式联调现场，工程师在建立正式 Modbus 轮询之前，常面临以下高频诉求：

- 验证 RS-232 / RS-485 硬件链路通断、波特率/校验位是否正确、A/B 线是否接反。
- 调试非标准私有二进制串口协议或 AT 指令集设备，需要快速发送原始 HEX/文本并查看原始报文。
- 手工计算 CRC16-Modbus / 累加和 / 异或校验易出错，需要自动拼接校验位与结束符。
- 上位机或从站硬件未到位时，需要通过规则自动应答模拟设备联调。
- 现场需在多个独立工具（如 SSCOM + NetAssist + Modbus Poll）之间频繁切换，工程配置分散难以沉淀。

### 1.2 产品目标

在 DevicePoller 内集成原生**串口调试模块**，并与现有「网络调试」共同构成统一的 **「通信调试」** 能力域：

1. **基础全覆盖**：完整覆盖主流串口工具的串口参数、硬件流控与引脚控制、分帧显示、ASCII/UTF-8/GBK/HEX 收发、断线自动重连与日志落盘能力，满足日常替代 SSCOM / XCOM / CoolTerm 的需求。
2. **工控特色聚焦**：一期同步将已有的**自动附加校验、编解码、脚本匹配与回复模板**抽离为 Socket 与 Serial 共享模块，让串口一期即具备快捷指令、定时发送与规则自动回复能力。
3. **体验高度一致**：沿用「网络调试」的“弹窗新建并锁定连接参数 + 左侧会话列表 + 主收发区 + 右侧脚本抽屉”交互心智，降低用户学习成本。
4. **开源商用合规且可演进**：仅使用开源、允许商用、无传染性协议的官方/合规组件，并为二期协议解码器、实时波形绘图与串口 ↔ Socket 透传桥接预留清晰接口。

### 1.3 目标用户与典型场景

| 用户角色 | 典型使用场景 | 核心诉求 |
|---------|-------------|---------|
| 工控 / 自动化工程师 | 现场排查 RS-485 仪表、传感器、PLC 串口通讯故障 | 规范化多串口会话管理、HEX 超时分帧、自动 CRC16-Modbus、GBK 中文解码、多条指令集沉淀 |
| 嵌入式 / 固件开发者 | 调试单片机（STM32/ESP32 等）串口输出、AT 模组交互 | UTF-8/GBK 文本日志、时间戳、DTR/RTS 控制复位、高速数据流不卡顿、USB 热插拔自动重连 |
| 系统集成 / 产线测试人员 | 模拟从站设备联调、老化压测与留存通讯日志 | 匹配特征帧自动回复、定时循环发送、长时间实时日志落盘 |

---

## 2. 串口通信库技术选型评估

结合 DevicePoller「前期闭源免费、远期商业化」（见 `docs/PRD.md`）的商业路线，以及仅采用**开源且允许商用、无传染性风险**组件的要求，对主流 .NET 串口方案进行横向评估：

### 2.1 候选方案对比

| 评估维度 | `System.IO.Ports`（微软官方） | `TouchSocket.SerialPorts` | `SerialPortStream`（RJCP） | `GodSharp.SerialPort` | `libserialport` .NET 绑定 |
|---------|-------------------------------|---------------------------|---------------------------|----------------------|---------------------------|
| **开源协议** | **MIT** | **Apache-2.0**（核心开源模块） | **MIT** | **MIT** | **LGPL-3.0**（底层 C 库） |
| **闭源商用合规** | 完全允许，无传染风险 | 允许（需注意避免触碰 TouchSocketPro 闭源付费扩展） | 完全允许 | 完全允许 | 需遵守 LGPL 动态链接/替换合规义务，风险高于 MIT |
| **底层实现** | Win32 Overlapped I/O + POSIX `termios` 原生库 | **底层仍依赖 `System.IO.Ports`** | Win32 API + Linux 原生 `libnserial.so` | **底层仍依赖 `System.IO.Ports`** | sigrok C 库 P/Invoke |
| **Win / Linux / macOS 跨平台** | **三端官方完整支持** | 继承 `System.IO.Ports` 三端能力 | Windows 好；Linux 需自带 `.so`；**macOS 支持弱** | 继承 `System.IO.Ports` | 需自编译多架构 native 动态库 |
| **硬件引脚控制（DTR/RTS/CTS/DSR/CD/Break）** | **原生完整暴露，控制直接** | 偏流式网络框架抽象，引脚精细控制不够直接 | 原生完整 | 部分封装 | 完整但绑定维护度低 |
| **现代异步 I/O 与防死锁** | 通过 `BaseStream.ReadAsync/WriteAsync` + `CancellationToken` 实现真异步 | 框架内置接收事件循环 | 原生异步 Stream | 事件封装为主 | 依赖封装质量 |
| **项目依赖增量** | **0 新增**（仓库已引入 `10.0.0`） | 需新增独立包 `TouchSocket.SerialPorts` | 需新增第三方包 + 原生运行时库 | 需新增第三方包 | 需新增绑定与 native 资产 |
| **长期维护风险** | 极低（随 .NET 10 LTS 同步维护） | 中（次版本 API 调整较活跃） | 中（近年迭代趋缓、macOS 短板） | 中低（个人维护） | 高（社区绑定零散） |

### 2.2 最终选型结论

1. **串口通信底层：直接采用 `System.IO.Ports 10.0.0`（MIT），并在 `DevicePoller.Core/Serial/` 中封装自有 `ISerialSession` 抽象**。
   - **为何不选 `TouchSocket.SerialPorts`**：其在 .NET 上底层本质仍是 `System.IO.Ports`，无法解决底层硬件枚举友好名或跨平台驱动限制，反而引入额外封装层与升级耦合，且会弱化串口调试工具对 `DTR/RTS/CTS/DSR/CD/Break` 引脚状态、帧错误事件以及自定义超时分帧的直接掌控。
   - **为何不选 `SerialPortStream` / `libserialport`**：前者在 macOS 与 Linux 原生库分发上存在明显短板；后者涉及 LGPL-3.0 商业合规负担且维护度弱。
   - **核心避坑要求**：`SystemSerialSession` 禁止使用易产生死锁与线程竞争的 `SerialPort.DataReceived` 同步回调，统一使用 `SerialPort.BaseStream.ReadAsync` / `WriteAsync` 搭配 `CancellationToken` 与独立后台读取循环，并在停止/断开时安全释放资源。
   - **端口友好名补齐**：`System.IO.Ports` 的 `GetPortNames()` 仅返回端口名（如 `COM3`）；桌面端通过注入 `ISerialPortEnumerator` 在 Windows 上使用轻量原生方式（注册表/SetupAPI）获取设备友好描述（如 `COM3 (USB-SERIAL CH340)`），失败或非 Windows 平台优雅降级为原始端口路径，不引入第三方串口枚举闭源包。
2. **GBK 中文编码支持：引入微软官方 `System.Text.Encoding.CodePages 10.0.0`（MIT）**。
   - 与仓库内 `.NET 10` 官方包同源同版本，完全开源、允许商用、跨平台一致，在应用/编解码初始化时注册 `CodePagesEncodingProvider.Instance`，即可原生支持 `GBK`（代码页 936）。

---

## 3. 现有资产复用与共享层抽离规划

一期明确执行 **Socket 与 Serial 共享能力抽离**，避免两套代码分叉维护：

| 现有组件 | 当前位置 | 一期重构与复用策略 |
|---------|---------|------------------|
| `SendSuffixBuilder` / `SendChecksumMode` / `SendTerminatorMode` | `DevicePoller.Core/Socket/` | **抽离至共享层**（如 `DevicePoller.Core/Messaging/`），Socket 与 Serial 共同调用 |
| `SocketDataEncoder` | `DevicePoller.Core/Socket/` | **抽离并增强为共享编解码器**，统一支持 `UTF-8`、`ASCII`、`GBK`、`HEX` 双向编解码与安全容错 |
| `SocketScriptMatcher` / `SocketReplyTemplate` / `SocketScriptOptions` | `DevicePoller.Core/Socket/` | **抽离至共享层**，统一支持手动、定时、自动回复（前缀/完整/包含、HEX 分组偏移匹配、长度精确匹配、回复模板） |
| `HexInputBehavior` | `DevicePoller/Behaviors/` | **直接复用**（HEX 输入实时过滤与自动空格排版） |
| `SerialParity` / `SerialStopBits` | `DevicePoller.Core/Modbus/` | 评估抽离至共享串口/公共枚举或由 Serial 复用，避免重复定义同类枚举 |
| `PollerProject` / `PollerProjectStore` | `DevicePoller.Core/Configuration/` | **向后兼容扩展**，新增 `SerialSessions` 列表（旧工程缺省为空列表） |
| `Strings.resx` / `Strings.en.resx` | `DevicePoller/Localization/` | **全量走双语资源**，新增「通信调试」分组与串口调试全部词条 |

### 与网络 Socket 调试的共性与差异

- **保持一致的部分**：新建会话弹窗创建并锁定连接核心参数、左侧会话列表管理、主工作区收发日志与过滤搜索、底部发送控制栏、右侧可折叠 3 标签脚本抽屉（快捷 / 定时 / 自动回复）。
- **串口专项差异点**：
  1. **物理端口枚举与冲突提示**：新建弹窗内支持一键刷新系统可用串口、展示硬件友好名，并明确提示与本软件 Modbus RTU 或外部工具的端口占用冲突。
  2. **字节流分帧（粘包/拆包）**：串口一期内置**超时分帧（默认 20ms）**与**按换行分帧**，避免二进制帧被硬件 FIFO 拆碎。
  3. **硬件控制线与引脚状态**：主工作区支持实时切换 DTR / RTS 电平并显示 CTS / DSR / CD 状态灯（硬件流控启用时 RTS 置灰提示由驱动接管）。
  4. **热插拔与断线自动重连**：妥善应对 USB 转串口线拔插与设备断电重启。

---

## 4. 版本规划与范围边界

### 4.1 一期范围（v1.0：FR-301 ~ FR-310）

交付具备完整基础收发、GBK 编码、自动校验、脚本自动回复、断线自动重连与实时日志落盘的工控主力串口工具，并同步完成 Socket/Serial 共享层抽离与「通信调试」导航分组重构。

### 4.2 二期规划（v1.1+：架构预留，一期不实现）

- **FR-321 协议帧解析器**：内置 Modbus RTU 报文解码视图 + 自定义 JSON 字段解析规则（帧头、长度、大小端、Int16/UInt32/Float/Bitfield）。
- **FR-322 实时多通道波形绘图**：支持轻量化文本/浮点流协议实时绘图、缩放、游标测值与 CSV 导出。
- **FR-323 串口 ↔ Socket 透传桥接**：将串口会话与已有 TCP/UDP 会话绑定，实现串口转网络透传。
- **FR-324 指令序列编排与发送限流**：多指令顺序步进执行（含延时与应答断言）、字节间延时（Inter-byte Delay）与行间延时。
- **FR-325 进阶终端与固件传输**：可选 ANSI/VT100 终端模式及 XMODEM / YMODEM 文件传输。

### 4.3 明确不做（Non-Goals）

- **不做内核驱动级串口监听（Sniffer）**：不拦截本机其他进程独占打开的串口流量。
- **不做 Browser（WASM）端串口支持**：Browser 端隐藏入口，一期不接入 Web Serial API。
- **不做重型免代码 3D/视频上位机引擎**：保持轻量专业的工控调试工具定位。

---

## 5. 一期功能需求详述（FR-301 ~ FR-310）

### FR-301：串口会话管理与端口枚举

| 项 | 说明 |
|----|------|
| 优先级 | P0（必备） |
| 目标 | 与网络调试保持一致的弹窗建会话、参数锁定体验，支持多串口并发管理与工程持久化 |

**详细需求**：

1. **多会话并行**：支持创建多个独立串口会话并并发运行，不同物理端口互不干扰。
2. **新建串口会话弹窗（创建后参数锁定）**：
   - 点击「新建会话」弹出 `SerialSessionDialog`（视觉与交互对齐 `SocketSessionDialog`）。
   - 弹窗内配置：会话名称（留空自动生成默认名，如“串口会话 1”）、所属分组、串口号（下拉枚举 + 刷新按钮 + 支持手动输入自定义路径）、波特率（预设下拉 + 自定义输入）、数据位、校验位、停止位、流控、初始 DTR/RTS 状态。
   - 弹窗确认创建后，上述**连接核心参数即锁定只读**（主工作区顶部以只读摘要条展示，不可在运行页随意篡改，保证历史日志与配置一致性）。
   - 若需变更端口或波特率，可通过「复制为新会话」（在弹窗中预填当前参数与脚本并允许修改后新建）或新建会话完成。
3. **会话管理与删除保护**：
   - 左侧会话列表展示会话名、连接状态指示点、参数摘要（如 `COM3 · 115200 · 8N1`）。
   - 支持删除会话（**打开中或重连中的会话禁止删除**），删除前需经 `IDialogService` 二次确认。
4. **串口枚举与友好名**：
   - 弹窗打开与点击刷新按钮时枚举系统可用串口。
   - Windows 优先展示 `COMx (设备描述)`（如 `COM3 (USB-SERIAL CH340)`），获取失败或 Linux/macOS 下展示原始端口路径（`/dev/ttyUSB0`、`/dev/cu.usbserial-*`）。
5. **工程持久化**：
   - 持久化至 `DevicePoller.project.json` 的 `SerialSessions` 字段（含连接参数、运行时偏好与全部脚本条目）。
   - 启动加载工程时恢复配置但**默认不自动打开串口**，避免误占用现场物理设备端口。

---

### FR-302：串口通信参数与硬件信号控制

| 项 | 说明 |
|----|------|
| 优先级 | P0（必备） |
| 目标 | 覆盖工控与嵌入式全场景串口参数，并在运行期提供必要的硬件引脚控制 |

**详细需求**：

1. **连接核心参数（弹窗配置，创建后锁定）**：
   - **波特率**：预设常用档位（1200、2400、4800、9600、19200、38400、57600、115200、230400、460800、921600），支持自定义正整数输入（范围校验 `300 ~ 4,000,000`；驱动不支持时打开报错并提示）。
   - **数据位**：5 / 6 / 7 / 8（默认 8）。
   - **校验位**：None / Odd / Even / Mark / Space（默认 None）。
   - **停止位**：1 / 1.5 / 2（默认 1；系统驱动不支持特定组合时打开阶段捕获并给出明确提示）。
   - **流控（Handshake）**：None / RequestToSend（RTS/CTS）/ XOnXOff / RequestToSendXOnXOff。
2. **运行时硬件引脚控制与指示（主工作区实时交互）**：
   - **DTR / RTS 实时开关**：串口打开后允许实时翻转 DTR / RTS 电平（当流控为 RTS/CTS 或软硬同时时，RTS 开关禁用并提示由硬件流控接管）。
   - **状态指示灯**：底部状态栏实时显示 `CTS`、`DSR`、`CD` 电平状态（驱动不支持的平台优雅降级隐藏）。
   - **Break 信号**：提供“发送 Break”短触发按钮（如持续 100ms 后自动恢复），满足特定唤醒或工业协议需求。

---

### FR-303：数据接收展示、GBK 编码与分帧策略

| 项 | 说明 |
|----|------|
| 优先级 | P0（必备） |
| 目标 | 清晰可读地展示二进制帧与中英文文本日志，彻底解决硬件拆包乱帧与 GBK 乱码问题 |

**详细需求**：

1. **显示模式与多字符编码（含 GBK）**：
   - 支持 **文本模式** 与 **HEX 模式** 一键实时切换，已缓存日志同步按当前模式重绘。
   - 一期必选字符编码：**`UTF-8`（默认）**、**`GBK`**、**`ASCII`**（通过 `System.Text.Encoding.CodePages` 注册代码页，覆盖国内工控仪表/PLC 中文输出；非法的字节序列以替代字符安全展示，不抛解码异常）。
2. **分帧策略（主工作区运行时可调）**：
   - **超时分帧（默认模式）**：配置帧间隔超时（默认 `20 ms`，范围 `0 ~ 5000 ms`）。连续接收字节间隔小于阈值时合并为一帧；设为 `0` 时关闭合包即时输出。
   - **按换行分帧**：按 `\n` / `\r\n` 切分为独立记录，单帧上限保护 `16 KB`（防止无换行连续流撑爆内存）。
   - **原始块模式**：每次底层异步读取完成即刻作为一条记录输出。
3. **日志展示与检索**：
   - 每条记录展示：毫秒时间戳（`HH:mm:ss.fff`，可开关）、方向标签（`TX` / `RX` / `SYS` 分色）、字节长度与格式化报文。
   - 支持**自动滚动 / 暂停滚动**（暂停仅冻结视口跟踪，后台照常接收不丢帧）。
   - 支持方向筛选（全部 / 仅 RX / 仅 TX）与关键字过滤搜索。
   - 支持单条复制报文、复制整行带时间戳日志、一键清屏。

---

### FR-304：数据发送、自动校验与文件发送

| 项 | 说明 |
|----|------|
| 优先级 | P0（必备） |
| 目标 | 基于共享层提供防呆发送、自动校验拼接与文件原始字节发送能力 |

**详细需求**：

1. **输入与格式化**：
   - 支持 **文本发送**（遵循当前会话选定编码 `UTF-8` / `GBK` / `ASCII`）与 **HEX 发送** 切换；HEX 模式复用 `HexInputBehavior` 实时过滤非法字符与空格格式化，奇数位 HEX 发送前拦截并提示。
   - 支持「发送后清空输入框」选项及快捷键发送（与网络调试保持一致）。
2. **自动附加校验与尾串（使用共享层 `SendSuffixBuilder`）**：
   - 校验模式：`None`、`CRC16-Modbus`、`CRC16-CCITT/XModem`、`CRC16-X25`、`Sum8`、`XorBcc`、`LRC`（仅对用户输入原文计算）。
   - 结束符：`None`、`CR (0x0D)`、`LF (0x0A)`、`CRLF (0x0D 0x0A)`。
   - 自定义尾串：按当前 HEX/文本模式解析并拼接至最末（不参与校验计算）。
   - 发送后日志记录**真实发出的完整字节序列**（含校验与尾串）。
3. **发送历史**：
   - 保留当前会话最近发送的 20 条记录（去重置顶），支持下拉快速回填。
4. **文件发送**：
   - 支持选择本地文件按原始字节流分块发送（如每块 1024 字节），显示发送进度百分比并支持中途取消。

---

### FR-305：快捷指令、定时发送与自动回复脚本（共享引擎）

| 项 | 说明 |
|----|------|
| 优先级 | P1（一期必备，基于 Socket/Serial 共享脚本层） |
| 目标 | 复刻并统一网络调试右侧脚本抽屉能力，满足重复指令、周期轮询与从站仿真 |

**详细需求**：

右侧可折叠脚本抽屉保留 3 个标签页，脚本配置随会话持久化：

1. **手动快捷指令（Quick / Manual）**：
   - 管理常用指令（名称、内容、HEX/文本、独立校验模式、独立结束符、自定义尾串），一键发送；支持增删改、复制与排序。
2. **定时循环发送（Timed）**：
   - 支持多条定时任务独立启停，最小周期 `100 ms`；会话打开后自动运行已启用定时脚本，关闭或断线时自动停止。
3. **规则自动回复（AutoReply）**：
   - 基于共享匹配引擎，支持前缀/完整/包含匹配、HEX 字节位分组匹配（如 `1=01, 3=03`）与数据长度精确匹配；回复内容支持模板及自动附加校验/结束符，支持可选回复延时（`0 ~ 5000 ms`）。
4. **脚本导入导出**：
   - 支持将当前会话脚本集导出为 JSON 文件或从 JSON 导入（追加/覆盖），便于跨工程、跨机器复用。

---

### FR-306：统计监控与热插拔/断线自动重连

| 项 | 说明 |
|----|------|
| 优先级 | P1（一期必备） |
| 目标 | 实时感知通信吞吐与端口异常，优雅恢复 USB 拔插与设备重启 |

**详细需求**：

1. **实时统计栏**：
   - 展示连接状态、锁定参数摘要、`CTS/DSR/CD` 状态灯、累计发送/接收字节数与帧数，支持一键清零计数器。
2. **端口占用与权限错误提示**：
   - 端口被本软件 Modbus RTU 连接或第三方软件占用时，明确提示占用/拒绝访问原因；Linux 权限不足时补充提示检查 `dialout`/`uucp` 权限。
3. **热插拔感知与断线自动重连（一期包含）**：
   - 运行中 USB 串口拔出或发生底层 `IOException` 时，立即安全关闭底层句柄、停止定时任务、记录 `SYS` 断线日志，绝不出现进程崩溃或句柄锁死。
   - 提供会话级 **「断线自动重连」** 开关（默认关闭，配置持久化）与重连间隔（默认 `2000 ms`）：开启后，意外断线进入 `Reconnecting` 状态并定时重试打开目标端口；恢复后切回 `Open` 状态并自动恢复已启用的定时/自动回复脚本；用户随时可点击「停止」中止重连。

---

### FR-307：日志导出与实时落盘

| 项 | 说明 |
|----|------|
| 优先级 | P1（一期必备） |
| 目标 | 既支持临时导出排查记录，也支持长时间老化监控完整留证 |

**详细需求**：

1. **手动导出**：
   - 导出当前缓存日志为格式化文本（`.txt` / `.log`，含时间戳、TX/RX 方向与内容）或原始二进制（`.bin`，仅导出 RX 原始字节）。
2. **实时日志落盘（一期包含）**：
   - 主工作区提供「实时落盘」开关；开启时选择保存文件（支持 `.log` / `.txt` 文本日志或 `.bin` 原始接收流），后台通过异步队列持续写入磁盘。
   - 实时落盘**独立于 UI 缓冲区 5,000 条裁剪上限**，确保长时间运行不丢记录。
   - 磁盘满或 I/O 写入失败时弹出提示并自动安全关闭落盘，不中断正常串口收发。

---

### FR-308：高性能与稳定性要求（非功能核心）

| 维度 | 指标与约束 |
|-----|----------|
| 吞吐与防卡顿 | 在 `115200 bps` 及 `921600 bps` 持续满流推送下，UI 保持流畅不假死；采用**后台独立异步读取 + 有界队列 + 30~50ms 节流批量刷新 UI** |
| 内存有界 | 单个会话 UI 视图默认上限 `5,000` 条（FIFO 裁剪），长时间挂机无内存泄漏 |
| 线程与异步规范 | 严禁 `.Result` / `.Wait()` 阻塞调用；I/O 全异步并传递 `CancellationToken`；UI 更新显式切回 UI 线程 |
| 资源可靠释放 | 关闭会话、切换工程或退出应用时，1 秒内可靠释放全部打开的 `SerialPort` 句柄、定时器和落盘文件流 |
| 现有功能零回归 | 共享层重构后，原有 Modbus TCP/RTU、点位监控、PLC 模拟器及网络 Socket 调试功能与测试 100% 回归通过 |

---

### FR-309：导航重构（「通信调试」分组）、多语言与主题适配

1. **导航栏整合（一期定案）**：
   - 将原「网络调试」一级分组演进为 **「通信调试」** 一级分组（`Main_CommGroup`），下设两个平级子菜单：
     - **网络调试**（原有 `SocketDebugViewModel`）
     - **串口调试**（新增 `SerialDebugViewModel`）
   - 侧边栏一级分组结构变为：**PLC 调试** → **通信调试**（网络调试 / 串口调试）→ **设置**。
2. **跨端入口裁剪规则**：
   - **Desktop（Windows / Linux / macOS）**：「通信调试」下同时显示「网络调试」与「串口调试」。
   - **Android / iOS**：一期「通信调试」下隐藏「串口调试」，保留现有「网络调试」子项不变。
   - **Browser（WASM）**：既无原生 Socket 也无串口能力，直接隐藏整个「通信调试」一级分组。
3. **多语言与主题**：
   - 全部文案录入 `Strings.resx` / `Strings.en.resx`，支持运行时热切换语言（继承 `LocalizationAwareViewModelBase`）。
   - 遵循 `App.axaml` 全局样式及 Semi.Avalonia Token，完整适配浅色/深色主题与侧边栏展开/收起状态。

---

### FR-310：跨平台兼容策略

| 平台 | 支持级别 | 实现与降级说明 |
|-----|---------|--------------|
| Windows（x64 / arm64） | 一期完整支持 | `System.IO.Ports` 全功能 + 桌面层获取串口友好名 + `CodePages` GBK 全支持 |
| Linux（x64 / arm64） | 一期支持 | 枚举 `/dev/ttyUSB*`、`/dev/ttyACM*`、`/dev/ttyS*`；权限不足时引导检查 `dialout`/`uucp` 组 |
| macOS（arm64 / x64） | 一期支持 | 枚举 `/dev/cu.*`、`/dev/tty.*`；驱动不支持的自定义波特率打开时捕获提示 |
| Android / iOS | 一期隐藏串口入口 | 保留「网络调试」，隐藏「串口调试」；后续按需立项 OTG/BLE |
| Browser（WASM） | 一期隐藏入口 | 隐藏「通信调试」分组，确保 `DevicePoller.Browser` 正常编译通过 |

---

## 6. 界面布局与交互规范

### 6.1 整体布局（参数弹窗创建锁定 + 统一通信调试心智）

```text
+---------------------------------------------------------------------------------------------------+
| [侧边栏]   | [左侧会话栏 240px]  | [主工作区]                                     | [右侧抽屉 300px]|
|            |                     |                                                |  (可折叠)       |
| PLC调试    | 串口会话 (2)   [+]  | ┌────────────────────────────────────────────┐ | [快捷|定时|回复]|
| 通信调试   | ─────────────────── | │ 温控表-485   [COM3 · 9600 · 8N1 · 无流控]  │ |                 |
|  ├ 网络调试| ● 温控表-485        | │ [DTR][RTS][Break] 分帧:[20ms▾] 编码:[GBK▾]│ | + 新建脚本      |
|  └ 串口调试|   COM3 · 9600       | │                 [ 自动重连 ]  [ 打开串口 ] │ | [导入] [导出]   |
|            | ○ 调试主板          | └────────────────────────────────────────────┘ |                 |
| 设置       |   COM5 · 115200     |                                                | ┌─────────────┐ |
|            |                     | [全部|RX|TX] [🔍 搜索...] [HEX] [时间戳]       | │ 读温度寄存器│ |
|            |                     | [暂停滚动] [实时落盘] [导出] [清空]            | │ HEX · CRC16 │ |
|            |                     | ┌────────────────────────────────────────────┐ | │ [发送][编辑]│ |
|            |                     | │ 10:21:03.112 [TX] 01 03 00 00 00 02 C4 0B  │ | └─────────────┘ |
|            |                     | │ 10:21:03.145 [RX] 01 03 04 00 FA 01 2C ..  │ |                 |
|            |                     | │ 10:21:04.112 [SYS] 串口 COM3 已打开        │ | ┌─────────────┐ |
|            |                     | └────────────────────────────────────────────┘ | │ 心跳轮询    │ |
|            |                     |                                                | │ 1000ms [开] │ |
|            |                     | ┌────────────────────────────────────────────┐ | └─────────────┘ |
|            |                     | │ [HEX] 校验:[CRC16-Modbus▼] 尾:[无▼] 历史▾  │ |                 |
|            |                     | │ ┌──────────────────────────────────┐ [发送]│ |                 |
|            |                     | │ │ 01 03 00 00 00 02                │ [文件]│ |                 |
|            |                     | │ └──────────────────────────────────┘       │ |                 |
|            |                     | └────────────────────────────────────────────┘ |                 |
|            |                     | 状态: 已打开 | CTS● DSR○ CD○ | TX:16B(2) RX:48B(6) [清零]      |
+---------------------------------------------------------------------------------------------------+
```

> 新建串口会话弹窗（点击 `[+]` 触发）：包含会话名称、所属分组、串口号（带刷新按钮与设备友好名，支持手动输入）、波特率（预设+自定义）、数据位、校验位、停止位、流控与初始 DTR/RTS 选项；点击确认后创建并锁定上述连接核心参数。

### 6.2 会话状态流转

```text
          打开串口                 成功
[Closed] ─────────► [Opening] ──────────► [Open]
   ▲                    │                   │   ▲
   │                    │ 失败              │   │ 重连成功
   │   手动关闭          ▼                   │   │
   ├─────────────── [Faulted] ◄─────────────┤   │
   │                                异常断开 │   │ (开启自动重连)
   │   手动停止                     (未开重连)▼   │
   └─────────────────────────────── [Reconnecting]
```

### 6.3 关键异常与边界交互

| 场景 | 预期系统行为 |
|-----|------------|
| 新建弹窗中未填/未选串口号点击确认 | 阻止提交，内联校验提示“请选择或输入串口号” |
| 端口被本软件 Modbus RTU 或外部工具占用 | 打开失败，恢复 `Closed` 状态，写 `SYS` 日志并 Toast 提示端口占用原因 |
| 串口打开中或重连中尝试删除会话 | 删除按钮禁用，防止句柄泄露 |
| 硬件流控（RTS/CTS）启用时操作 RTS 开关 | RTS 开关置灰并提示“当前由硬件流控管理” |
| HEX 模式下输入奇数位（如 `01 0`）点击发送 | 阻止发送，提示“十六进制字节长度必须为偶数”，保留输入 |
| 串口运行中 USB 线被拔出 | 立即停止读写与定时脚本，释放句柄；未开重连切至 `Faulted`，已开重连切至 `Reconnecting` 并按间隔重试 |
| 实时落盘时磁盘满或路径不可写 | 弹窗/Toast 提示写入错误并自动安全关闭落盘开关，不影响正常串口收发 |
| 空会话列表状态 | 右侧展示空态引导与「新建串口会话」主按钮（与网络调试页风格一致） |

---

## 7. 技术架构建议（贴合仓库规范）

严格遵循仓库 `AGENTS.md`（`DevicePoller.Core` 零 UI 引用、MVVM `[ObservableProperty]` 分部属性、`#region` 中文分组、`_camelCase` 私有字段、非必要不拆多余 View/ViewModel）：

### 7.1 共享通信消息层（一期同步抽离：`DevicePoller.Core/Messaging/`）

将原 `DevicePoller.Core/Socket/` 中与传输无关的通用算法上提为共享层，供 Socket 与 Serial 共同使用：

- `SendSuffixBuilder`、`SendChecksumMode`、`SendTerminatorMode`（校验计算与尾串拼接）
- `MessageDataEncoder`（原 `SocketDataEncoder` 升级：统一支持 `TextEncodingKind { Utf8, Ascii, Gbk }` + HEX 互转，静态初始化注册 `CodePagesEncodingProvider.Instance`）
- `MessageScriptMatcher`、`MessageReplyTemplate`、`MessageScriptType`、`MessageMatchType`（统一脚本匹配与自动回复模板）
- 持久化模型兼容：保留现有 `SocketPresetMessageConfig` JSON 字段名不变，确保已有工程文件反序列化 100% 兼容，串口脚本复用同等字段结构（可抽取公共基类或共享配置模型 `DebugPresetMessageConfig`）。

### 7.2 串口核心层（`DevicePoller.Core/Serial/`）

- `ISerialSession`（继承 `IAsyncDisposable`）：`IsOpen`、`Settings`、`PinState`、`DataReceived`、`StateChanged`、`PinChanged`、`OpenAsync`、`CloseAsync`、`SendAsync`、`SetDtr`、`SetRts`、`SendBreakAsync`。
- `ISerialSessionFactory`：创建串口会话，便于单元测试注入 Fake/Stub。
- `ISerialPortEnumerator` + `SerialPortInfo(string PortName, string DisplayName)`：默认实现调用 `SerialPort.GetPortNames()`；桌面壳工程可注入 Windows 友好名增强实现。
- `SerialSessionSettings`：端口名、波特率、数据位、校验位、停止位、流控、初始 DTR/RTS、分帧模式、帧超时毫秒数、文本编码、断线自动重连开关与重试间隔。
- `SerialFrameAggregator`：纯逻辑分帧聚合器（超时合包、换行切分、最大单帧保护），零硬件依赖，100% 单元测试覆盖。
- `SystemSerialSession`：基于 `System.IO.Ports.SerialPort` 的实现，通过 `BaseStream.ReadAsync` / `WriteAsync` 实现真正异步 I/O，彻底规避同步回调死锁。

### 7.3 UI 与 ViewModel 层（`DevicePoller/`）

- `Views/Serial/SerialDebugView.axaml(.cs)` + `ViewModels/Serial/SerialDebugViewModel.cs`
- `ViewModels/Serial/SerialSessionViewModel.cs`（单会话状态机、节流批量刷新与 5,000 条裁剪、自动重连循环、实时异步落盘器、统计计数与脚本抽屉状态）
- `Views/Dialogs/SerialSessionDialogWindow.axaml(.cs)` + `ViewModels/Dialogs/SerialSessionDialogViewModel.cs`（对齐 `SocketSessionDialog`）
- `MainViewModel`：重构导航组为「通信调试」（下挂「网络调试」「串口调试」），按平台能力裁剪可见项，订阅 `SerialDebug.ProjectChanged` 自动保存工程。
- `App.axaml.cs`：完成 `ISerialSessionFactory`、`ISerialPortEnumerator`、`SerialDebugViewModel` DI 注册。

### 7.4 工程配置与依赖变更清单

- `Directory.Packages.props`：新增 `<PackageVersion Include="System.Text.Encoding.CodePages" Version="10.0.0" />`（MIT 官方包）；串口复用已有 `System.IO.Ports 10.0.0`。
- `DevicePoller.Core/Configuration/PollerProject.cs`：新增 `public List<SerialSessionConfig> SerialSessions { get; set; } = [];`（保持向后兼容）。

---

## 8. 已确认决策记录

以下关键决策已由项目负责人确认定案，作为后续技术设计与开发的强制依据：

| 序号 | 决策项 | 定案结论 |
|-----|-------|---------|
| 1 | 侧边栏导航归属 | 将「网络调试」与「串口调试」合并进新的 **「通信调试」** 一级分组 |
| 2 | 串口参数编辑交互 | 与网络调试一致：**通过新建弹窗创建，创建后连接核心参数锁定** |
| 3 | 共享层抽离时机 | **一期同步抽离**：校验拼接、编解码、脚本匹配与回复模板统一为 Socket 与 Serial 共享模块 |
| 4 | GBK 中文编码支持 | **一期必须支持 GBK**，引入微软官方 MIT 许可的 `System.Text.Encoding.CodePages` |
| 5 | 断线自动重连与实时落盘 | **全部保留在一期交付** |
| 6 | 串口通信底层库选型 | **直接基于已有 `System.IO.Ports 10.0.0`（MIT）封装自有 `ISerialSession`**，不引入 `TouchSocket.SerialPorts` 或其他非必要第三方串口库 |

---

## 9. 里程碑与验收标准

### 9.1 建议研发拆分

| 阶段 | 核心交付 | 预估工作量 |
|-----|---------|----------|
| **M1：共享层抽离与串口 Core 引擎** | Socket/Serial 共享校验、编解码（含 GBK `CodePages`）、脚本匹配抽离；`ISerialSession`、`SystemSerialSession`、`SerialFrameAggregator`、`ISerialPortEnumerator`、`PollerProject` 扩展 + 完整单元测试 | 4~5 工作日 |
| **M2：ViewModel、重连与落盘** | `SerialDebugViewModel`、`SerialSessionViewModel`、`SerialSessionDialogViewModel`、共享脚本协同、断线自动重连与异步实时落盘 + ViewModel 单元测试 | 3~4 工作日 |
| **M3：UI 视图、导航重构与集成** | `SerialDebugView.axaml`、`SerialSessionDialogWindow.axaml`、双语 `resx`、Light/Dark 主题、`MainViewModel`「通信调试」分组重构与 DI 注册 | 3 工作日 |
| **M4：联调压测与全端回归** | 虚拟串口对打（com0com / socat）、实机 USB-TTL/RS-485 拔插重连测试、GBK/HEX 与高速流压测、Modbus RTU 端口冲突验证、Desktop + Browser 编译验证 | 2 工作日 |

### 9.2 验收标准（Definition of Done）

1. **功能完整**：FR-301 ~ FR-310 全部验收通过，新建弹窗参数锁定、GBK 收发无乱码、断线重连与实时落盘稳定可用，双语与暗/亮主题正常。
2. **自动化验证全绿**：
   - `dotnet build ./DevicePoller.Desktop/DevicePoller.Desktop.csproj` 0 警告 0 错误。
   - `dotnet build ./DevicePoller.Browser/DevicePoller.Browser.csproj` 构建通过且浏览器端正确隐藏「通信调试」分组。
   - `dotnet test ./DevicePoller.Core.Tests/DevicePoller.Core.Tests.csproj` 原有全部测试（含 Socket 与 Modbus）及新增共享层/串口单元测试 100% 通过。
3. **稳定性验证**：
   - 虚拟串口 `115200 bps` 持续发送 10 万字节以上，界面流畅不卡顿、统计计数 100% 准确、落盘文件完整、内存无持续增长。
   - 实机拔插 USB 转串口线 5 次以上无崩溃无句柄残留，自动重连恢复正常。
   - 现有 PLC 调试与网络 Socket 调试零回归。