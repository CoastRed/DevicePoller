namespace DevicePoller.Core.Modbus;

/// <summary>Modbus 传输类型</summary>
public enum ModbusTransport
{
    /// <summary>Modbus TCP</summary>
    Tcp,

    /// <summary>Modbus RTU（串口）</summary>
    Rtu,

    /// <summary>经 TCP 传输的 RTU 帧（串口服务器透传）</summary>
    RtuOverTcp,
}

/// <summary>串口校验位</summary>
public enum SerialParity
{
    /// <summary>无校验</summary>
    None,

    /// <summary>偶校验</summary>
    Even,

    /// <summary>奇校验</summary>
    Odd,
}

/// <summary>串口停止位</summary>
public enum SerialStopBits
{
    /// <summary>1 位</summary>
    One,

    /// <summary>2 位</summary>
    Two,
}

/// <summary>Modbus 连接参数（各传输类型共用一份，按 Transport 取用）</summary>
public sealed record ModbusConnectionSettings
{
    /// <summary>传输类型，默认 TCP</summary>
    public ModbusTransport Transport { get; init; } = ModbusTransport.Tcp;

    /// <summary>TCP / RTU over TCP：主机地址</summary>
    public string Host { get; init; } = "127.0.0.1";

    /// <summary>TCP / RTU over TCP：端口（Modbus 标准端口 502）</summary>
    public int Port { get; init; } = 502;

    /// <summary>RTU：串口名（Windows 为 COMx，Linux 为 /dev/ttySx 等）</summary>
    public string PortName { get; init; } = "COM1";

    /// <summary>RTU：波特率</summary>
    public int BaudRate { get; init; } = 9600;

    /// <summary>RTU：校验位</summary>
    public SerialParity Parity { get; init; } = SerialParity.None;

    /// <summary>RTU：停止位</summary>
    public SerialStopBits StopBits { get; init; } = SerialStopBits.One;


    /// <summary>多寄存器数据排列方式，默认 ABCD（标准大端）</summary>
    public RegisterWordOrder RegisterWordOrder { get; init; } = RegisterWordOrder.ABCD;

    /// <summary>读写超时（毫秒）</summary>
    public int TimeoutMilliseconds { get; init; } = 1000;
}

/// <summary>寄存器字节/字排列方式（多寄存器数据解码顺序）</summary>
public enum RegisterWordOrder
{
    /// <summary>ABCD：大端，Modbus 标准</summary>
    ABCD,

    /// <summary>BADC：字内字节交换</summary>
    BADC,

    /// <summary>CDAB：字交换</summary>
    CDAB,

    /// <summary>DCBA：全字节反转</summary>
    DCBA,
}