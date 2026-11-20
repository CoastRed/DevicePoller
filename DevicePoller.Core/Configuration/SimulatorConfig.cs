using DevicePoller.Core.Modbus;

namespace DevicePoller.Core.Configuration;

/// <summary>模拟器配置根节点（工程文件 Simulator 字段）</summary>
public sealed class SimulatorConfig
{
    /// <summary>虚拟 PLC 列表（每个实例独立端口/串口，可并行运行）</summary>
    public List<SimulatedServerConfig> Servers { get; set; } = [];

    /// <summary>一键写入脚本列表（步骤按列表顺序执行）</summary>
    public List<SimulatorWriteScriptConfig> WriteScripts { get; set; } = [];
}

/// <summary>虚拟 PLC（一个 Modbus 从站服务实例）</summary>
public sealed class SimulatedServerConfig
{
    /// <summary>显示名称（全局唯一）</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>标签（用于筛选与分组展示）</summary>
    public List<string> Tags { get; set; } = [];

    /// <summary>传输协议</summary>
    public ModbusTransport Protocol { get; set; } = ModbusTransport.Tcp;

    /// <summary>TCP 监听端口（Modbus 标准 502）</summary>
    public int Port { get; set; } = 502;

    /// <summary>TCP 绑定地址（默认 127.0.0.1）</summary>
    public string Host { get; set; } = "127.0.0.1";

    /// <summary>RTU 串口名（Windows 为 COMx）</summary>
    public string PortName { get; set; } = "COM1";

    /// <summary>RTU 波特率（默认 9600）</summary>
    public int BaudRate { get; set; } = 9600;

    /// <summary>RTU 校验位</summary>
    public SerialParity Parity { get; set; } = SerialParity.None;

    /// <summary>RTU 停止位</summary>
    public SerialStopBits StopBits { get; set; } = SerialStopBits.One;

    /// <summary>
    /// 数据顺序（PLC 级）：决定该 PLC 全部数据区段从存储读取/写入时的字序；
    /// 存储本身只存原始 16 位字与位，与字序无关
    /// </summary>
    public RegisterWordOrder WordOrder { get; set; } = RegisterWordOrder.ABCD;

    /// <summary>响应从站上限（预注册 1..N；未配置从站号返回全 0 数据而非断连）</summary>
    public int MaxResponsiveUnitId { get; set; } = SimulatedPlcServer.DefaultMaxResponsiveUnitId;

    /// <summary>从站列表（UnitId 与数据区段、稀疏存储绑定）</summary>
    public List<SimulatedSlaveConfig> Slaves { get; set; } = [];
}

/// <summary>
/// 虚拟从站：UnitId、数据区段（类型化视图）与原始稀疏存储。
/// 原始值按“从站级”存储——线圈/离散输入存位，输入/保持寄存器存 16 位字，
/// 与数据类型、字序无关；区段只声明如何解释这些原始值
/// </summary>
public sealed class SimulatedSlaveConfig
{
    /// <summary>从站号 UnitId（1-247，PLC 内唯一）</summary>
    public byte UnitId { get; set; } = 1;

    /// <summary>数据区段列表（类型化视图，允许同地址不同类型并存）</summary>
    public List<SimulatedSegmentConfig> Segments { get; set; } = [];

    /// <summary>线圈区原始位值（地址→值，稀疏；未记录按 0）</summary>
    public Dictionary<ushort, bool> CoilValues { get; set; } = [];

    /// <summary>离散输入区原始位值（地址→值，稀疏；未记录按 0）</summary>
    public Dictionary<ushort, bool> DiscreteInputValues { get; set; } = [];

    /// <summary>输入寄存器区原始字值（地址→值，稀疏；未记录按 0）</summary>
    public Dictionary<ushort, ushort> InputRegisterValues { get; set; } = [];

    /// <summary>保持寄存器区原始字值（地址→值，稀疏；未记录按 0）</summary>
    public Dictionary<ushort, ushort> HoldingRegisterValues { get; set; } = [];
}

/// <summary>
/// 数据区段（类型化视图）：声明“从哪个区、从哪个地址起、按什么数据类型解释多少个元素”。
/// 数量为元素个数（如 Float32 数量 3 = 占 6 个寄存器、显示 3 行）；
/// 允许同地址不同类型的段并存，段删除不影响原始存储
/// </summary>
public sealed class SimulatedSegmentConfig
{
    /// <summary>点位名称（可选；单元素区段直接显示，多元素区段显示为 名称-序号）</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>区类型（四个读功能码之一，决定数据区）</summary>
    public ModbusFunctionCode FunctionCode { get; set; } = ModbusFunctionCode.ReadHoldingRegisters;

    /// <summary>起始地址（0 基，寄存器/位地址）</summary>
    public ushort Start { get; set; }

    /// <summary>数量（元素个数；寄存器区实际占用 = 数量 × 类型寄存器数）</summary>
    public ushort Count { get; set; } = 1;

    /// <summary>数据类型（位区固定 Bool；寄存器区默认 UInt16，不可为 Bool）</summary>
    public RegisterDataType DataType { get; set; } = RegisterDataType.UInt16;
}

/// <summary>一键写入脚本：把不同虚拟 PLC 的点位按可控顺序写入指定值</summary>
public sealed class SimulatorWriteScriptConfig
{
    /// <summary>脚本名称（工程内唯一）</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>写入步骤列表；列表顺序即执行顺序，允许同一点位出现多次</summary>
    public List<SimulatorWriteStepConfig> Steps { get; set; } = [];
}

/// <summary>一键写入步骤：引用已配置的类型化点位及其目标值</summary>
public sealed class SimulatorWriteStepConfig
{
    /// <summary>目标虚拟 PLC 名称</summary>
    public string ServerName { get; set; } = string.Empty;

    /// <summary>目标从站号</summary>
    public byte SlaveId { get; set; }

    /// <summary>目标区类型</summary>
    public ModbusFunctionCode FunctionCode { get; set; }

    /// <summary>目标数据类型；同地址多类型并存时用于消歧</summary>
    public RegisterDataType DataType { get; set; }

    /// <summary>目标元素首地址（0 基）</summary>
    public ushort Address { get; set; }

    /// <summary>写入值文本；Bool 支持 0/1/True/False</summary>
    public string ValueText { get; set; } = string.Empty;
}
