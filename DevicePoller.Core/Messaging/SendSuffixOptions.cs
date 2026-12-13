namespace DevicePoller.Core.Messaging;

/// <summary>发送附加校验模式（校验只对用户原始输入计算）</summary>
public enum SendChecksumMode
{
    /// <summary>无校验</summary>
    None,

    /// <summary>CRC16 Modbus（低字节在前）</summary>
    Crc16Modbus,

    /// <summary>CRC16 CCITT/XModem（高字节在前）</summary>
    Crc16Ccitt,

    /// <summary>CRC16 X25（低字节在前）</summary>
    Crc16X25,

    /// <summary>累加和（低 8 位）</summary>
    Sum8,

    /// <summary>异或校验（单字节）</summary>
    XorBcc,

    /// <summary>LRC（求和取补单字节）</summary>
    Lrc,
}

/// <summary>发送附加结束符模式</summary>
public enum SendTerminatorMode
{
    /// <summary>无结束符</summary>
    None,

    /// <summary>回车（0x0D）</summary>
    Cr,

    /// <summary>换行（0x0A）</summary>
    Lf,

    /// <summary>回车换行（0x0D 0x0A）</summary>
    Crlf,
}