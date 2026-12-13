namespace DevicePoller.Core.Socket;

/// <summary>网络调试会话数据接收事件参数</summary>
public sealed class SocketDataReceivedEventArgs : EventArgs
{
    /// <summary>数据来源端点（TCP 为远端地址，UDP 为发送方地址）</summary>
    public required string RemoteEndPoint { get; init; }

    /// <summary>接收数据副本（回调内复制，不受底层缓冲复用影响）</summary>
    public required byte[] Data { get; init; }

    /// <summary>TCP 服务端场景的客户端标识（定向回复用），其他场景为 null</summary>
    public string? ClientId { get; init; }
}

/// <summary>网络调试会话状态变化事件参数</summary>
public sealed class SocketStateChangedEventArgs : EventArgs
{
    /// <summary>true 表示连接建立或会话启动；false 表示连接断开或会话停止</summary>
    public required bool IsConnected { get; init; }

    /// <summary>状态描述（远端地址、原因等）</summary>
    public required string Message { get; init; }

    /// <summary>TCP 服务端场景的客户端标识（定向发送用），其他场景为 null</summary>
    public string? ClientId { get; init; }
}

/// <summary>网络调试会话抽象（TCP 服务端 / TCP 客户端 / UDP）</summary>
public interface ISocketSession : IAsyncDisposable
{
    /// <summary>会话类型</summary>
    SocketSessionKind Kind { get; }

    /// <summary>会话是否正在运行</summary>
    bool IsRunning { get; }

    /// <summary>接收数据事件</summary>
    event EventHandler<SocketDataReceivedEventArgs>? DataReceived;

    /// <summary>连接状态变化事件</summary>
    event EventHandler<SocketStateChangedEventArgs>? StateChanged;

    /// <summary>启动会话（监听 / 连接 / 绑定端口）</summary>
    Task StartAsync(CancellationToken cancellationToken = default);

    /// <summary>停止会话</summary>
    Task StopAsync();

    /// <summary>发送数据；TCP 服务端 targetId 为 null 时向全部客户端广播</summary>
    Task SendAsync(byte[] data, string? targetId = null, CancellationToken cancellationToken = default);
}