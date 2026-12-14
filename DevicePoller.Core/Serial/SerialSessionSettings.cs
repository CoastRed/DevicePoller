using DevicePoller.Core.Messaging;

namespace DevicePoller.Core.Serial;

/// <summary>串口调试会话配置（连接核心参数创建后锁定，运行偏好可随时调整）</summary>
public sealed record SerialSessionSettings
{
    /// <summary>最小允许自定义波特率</summary>
    public const int MinBaudRate = 300;

    /// <summary>最大允许自定义波特率</summary>
    public const int MaxBaudRate = 4_000_000;

    /// <summary>最大允许帧超时毫秒数</summary>
    public const int MaxFrameTimeoutMilliseconds = 5000;

    /// <summary>最小断线自动重连间隔毫秒数</summary>
    public const int MinReconnectIntervalMilliseconds = 500;

    /// <summary>常用标准波特率选项</summary>
    public static IReadOnlyList<int> StandardBaudRates { get; } =
    [
        1200, 2400, 4800, 9600, 19200, 38400, 57600, 115200, 230400, 460800, 921600,
    ];

    /// <summary>支持的数据位选项</summary>
    public static IReadOnlyList<int> StandardDataBits { get; } = [5, 6, 7, 8];

    /// <summary>串口名称（如 COM3、/dev/ttyUSB0、/dev/cu.usbserial-0001）</summary>
    public string PortName { get; init; } = string.Empty;

    /// <summary>波特率（默认 115200）</summary>
    public int BaudRate { get; init; } = 115200;

    /// <summary>数据位（5/6/7/8，默认 8）</summary>
    public int DataBits { get; init; } = 8;

    /// <summary>校验位（默认无校验）</summary>
    public SerialPortParity Parity { get; init; } = SerialPortParity.None;

    /// <summary>停止位（默认 1 位）</summary>
    public SerialPortStopBits StopBits { get; init; } = SerialPortStopBits.One;

    /// <summary>流控方式（默认无流控）</summary>
    public SerialHandshake Handshake { get; init; } = SerialHandshake.None;

    /// <summary>打开串口时初始 DTR 电平</summary>
    public bool DtrEnable { get; init; }

    /// <summary>打开串口时初始 RTS 电平</summary>
    public bool RtsEnable { get; init; }

    /// <summary>收发是否按十六进制解析与显示</summary>
    public bool UseHex { get; init; }

    /// <summary>文本收发字符编码（默认 UTF-8，支持 GBK/ASCII）</summary>
    public TextEncodingKind TextEncoding { get; init; } = TextEncodingKind.Utf8;

    /// <summary>接收分帧模式（默认超时分帧）</summary>
    public SerialFrameMode FrameMode { get; init; } = SerialFrameMode.Timeout;

    /// <summary>超时分帧阈值毫秒数（0 表示不合包即时输出，默认 20ms）</summary>
    public int FrameTimeoutMilliseconds { get; init; } = 20;

    /// <summary>是否开启断线自动重连</summary>
    public bool AutoReconnect { get; init; }

    /// <summary>断线自动重连间隔毫秒数（默认 2000ms）</summary>
    public int ReconnectIntervalMilliseconds { get; init; } = 2000;

    /// <summary>发送附加校验模式</summary>
    public SendChecksumMode ChecksumMode { get; init; }

    /// <summary>发送附加结束符模式</summary>
    public SendTerminatorMode TerminatorMode { get; init; }

    /// <summary>发送自定义尾串（按编码模式解析，不参与校验）</summary>
    public string CustomSuffix { get; init; } = string.Empty;

    /// <summary>当前流控是否由硬件接管 RTS 信号</summary>
    public bool IsRtsControlledByHardware => Handshake is SerialHandshake.RequestToSend or SerialHandshake.RequestToSendXOnXOff;

    /// <summary>校验串口连接核心参数是否合法；失败返回对应本地化错误键</summary>
    public bool TryValidate(out string errorKey)
    {
        if (string.IsNullOrWhiteSpace(PortName))
        {
            errorKey = "Serial_ErrPortRequired";
            return false;
        }

        if (BaudRate is < MinBaudRate or > MaxBaudRate)
        {
            errorKey = "Serial_ErrBaudRateRange";
            return false;
        }

        if (DataBits is < 5 or > 8)
        {
            errorKey = "Serial_ErrDataBitsRange";
            return false;
        }

        errorKey = string.Empty;
        return true;
    }

    /// <summary>生成简短串口规格串（如 8N1、7E2）</summary>
    public string FormatFrameSpec()
    {
        var parityChar = Parity switch
        {
            SerialPortParity.Odd => "O",
            SerialPortParity.Even => "E",
            SerialPortParity.Mark => "M",
            SerialPortParity.Space => "S",
            _ => "N",
        };
        var stopText = StopBits switch
        {
            SerialPortStopBits.OnePointFive => "1.5",
            SerialPortStopBits.Two => "2",
            _ => "1",
        };
        return $"{DataBits}{parityChar}{stopText}";
    }
}