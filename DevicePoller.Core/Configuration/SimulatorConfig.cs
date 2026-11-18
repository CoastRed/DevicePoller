using DevicePoller.Core.Modbus;

namespace DevicePoller.Core.Configuration;

/// <summary>模拟器配置根节点（工程文件 Simulator 字段）</summary>
public sealed class SimulatorConfig
{
    /// <summary>虚拟 PLC 列表（每个实例独立端口，可并行运行）</summary>
    public List<SimulatedServerConfig> Servers { get; set; } = [];
}

/// <summary>虚拟 PLC（一个 Modbus TCP 从站服务实例）</summary>
public sealed class SimulatedServerConfig
{
    /// <summary>显示名称（全局唯一）</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>标签（用于筛选与分组展示）</summary>
    public List<string> Tags { get; set; } = [];

    /// <summary>传输协议（当前仅支持 ModbusTcp）</summary>
    public ModbusTransport Protocol { get; set; } = ModbusTransport.Tcp;

    /// <summary>监听端口（Modbus 标准 502，仅 TCP）</summary>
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

    /// <summary>多寄存器排列方式（默认 ABCD 标准大端，供解码显示使用）</summary>
    public RegisterWordOrder WordOrder { get; set; } = RegisterWordOrder.ABCD;

    /// <summary>从站列表（UnitId 与数据区段绑定）</summary>
    public List<SimulatedSlaveConfig> Slaves { get; set; } = [];
}

/// <summary>虚拟从站（UnitId 及其数据区段与寄存器值）</summary>
public sealed class SimulatedSlaveConfig
{
    /// <summary>从站号 UnitId（1-247，PLC 内唯一）</summary>
    public byte UnitId { get; set; } = 1;

    /// <summary>数据区段列表（手动添加 + 主站访问自动登记）</summary>
    public List<SimulatedSegmentConfig> Segments { get; set; } = [];
}

/// <summary>数据区段（同类型内不重叠；值稀疏存储，仅保存已编辑地址）</summary>
public sealed class SimulatedSegmentConfig
{
    /// <summary>区类型（四个读功能码之一，决定数据区）</summary>
    public ModbusFunctionCode FunctionCode { get; set; } = ModbusFunctionCode.ReadHoldingRegisters;

    /// <summary>起始地址（0 基）</summary>
    public ushort Start { get; set; }

    /// <summary>数量（≥1）</summary>
    public ushort Count { get; set; } = 1;

    /// <summary>线圈/离散输入的布尔值（地址→值，稀疏）</summary>
    public Dictionary<ushort, bool> CoilValues { get; set; } = [];

    /// <summary>寄存器的数值（地址→0-65535，稀疏）</summary>
    public Dictionary<ushort, ushort> RegisterValues { get; set; } = [];
}
