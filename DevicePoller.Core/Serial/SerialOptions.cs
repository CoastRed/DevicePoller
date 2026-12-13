namespace DevicePoller.Core.Serial;

/// <summary>通用串口校验位</summary>
public enum SerialPortParity
{
    /// <summary>无校验</summary>
    None,

    /// <summary>奇校验</summary>
    Odd,

    /// <summary>偶校验</summary>
    Even,

    /// <summary>标记校验（恒为 1）</summary>
    Mark,

    /// <summary>空格校验（恒为 0）</summary>
    Space,
}

/// <summary>通用串口停止位</summary>
public enum SerialPortStopBits
{
    /// <summary>1 位停止位</summary>
    One,

    /// <summary>1.5 位停止位</summary>
    OnePointFive,

    /// <summary>2 位停止位</summary>
    Two,
}

/// <summary>串口硬件与软件流控方式</summary>
public enum SerialHandshake
{
    /// <summary>无流控</summary>
    None,

    /// <summary>硬件流控（RTS/CTS）</summary>
    RequestToSend,

    /// <summary>软件流控（XON/XOFF）</summary>
    XOnXOff,

    /// <summary>同时启用硬件与软件流控</summary>
    RequestToSendXOnXOff,
}

/// <summary>串口接收数据分帧策略</summary>
public enum SerialFrameMode
{
    /// <summary>按字节间隔超时合包（适合二进制与 Modbus 帧）</summary>
    Timeout,

    /// <summary>按换行符切分（适合 AT 指令与文本日志）</summary>
    LineBreak,

    /// <summary>不合包，按底层读取块原样输出</summary>
    Raw,
}