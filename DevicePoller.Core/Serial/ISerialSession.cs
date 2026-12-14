namespace DevicePoller.Core.Serial;

/// <summary>串口数据接收事件参数</summary>
public sealed class SerialDataReceivedEventArgs : EventArgs
{
    /// <summary>接收字节副本（独立数组，不受底层读缓冲复用影响）</summary>
    public required byte[] Data { get; init; }
}

/// <summary>串口连接状态变化事件参数</summary>
public sealed class SerialStateChangedEventArgs : EventArgs
{
    /// <summary>true 表示串口已打开；false 表示已关闭或异常断开</summary>
    public required bool IsOpen { get; init; }

    /// <summary>true 表示非手动关闭导致的意外断开（如 USB 拔出或驱动故障）</summary>
    public bool IsUnexpectedDisconnect { get; init; }

    /// <summary>状态说明或错误信息</summary>
    public required string Message { get; init; }
}

/// <summary>串口硬件引脚电平变化事件参数</summary>
public sealed class SerialPinChangedEventArgs : EventArgs
{
    /// <summary>最新引脚状态快照</summary>
    public required SerialPinState PinState { get; init; }
}

/// <summary>串口调试会话抽象</summary>
public interface ISerialSession : IAsyncDisposable
{
    /// <summary>会话串口配置</summary>
    SerialSessionSettings Settings { get; }

    /// <summary>当前串口是否处于打开状态</summary>
    bool IsOpen { get; }

    /// <summary>当前硬件状态引脚快照</summary>
    SerialPinState PinState { get; }

    /// <summary>接收到底层字节块事件</summary>
    event EventHandler<SerialDataReceivedEventArgs>? DataReceived;

    /// <summary>串口开关或异常断开事件</summary>
    event EventHandler<SerialStateChangedEventArgs>? StateChanged;

    /// <summary>硬件状态引脚（CTS/DSR/CD）变化事件</summary>
    event EventHandler<SerialPinChangedEventArgs>? PinChanged;

    /// <summary>打开串口并启动后台异步读取循环</summary>
    Task OpenAsync(CancellationToken cancellationToken = default);

    /// <summary>安全关闭串口并停止后台读取循环</summary>
    Task CloseAsync();

    /// <summary>异步发送原始字节数组</summary>
    Task SendAsync(byte[] data, CancellationToken cancellationToken = default);

    /// <summary>实时设置 DTR 电平</summary>
    void SetDtr(bool enabled);

    /// <summary>实时设置 RTS 电平（硬件流控接管时忽略）</summary>
    void SetRts(bool enabled);

    /// <summary>发送指定持续时间的 Break 信号</summary>
    Task SendBreakAsync(int durationMilliseconds = 100, CancellationToken cancellationToken = default);
}

/// <summary>串口会话工厂（便于单元测试注入测试桩）</summary>
public interface ISerialSessionFactory
{
    /// <summary>按配置创建串口会话实例</summary>
    ISerialSession Create(SerialSessionSettings settings);
}