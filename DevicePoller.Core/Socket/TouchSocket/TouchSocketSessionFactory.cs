namespace DevicePoller.Core.Socket.TouchSocket;

/// <summary>基于 TouchSocket 的网络调试会话工厂</summary>
public sealed class TouchSocketSessionFactory : ISocketSessionFactory
{
    /// <summary>按类型与参数创建会话实例</summary>
    public ISocketSession Create(SocketSessionKind kind, SocketSessionSettings settings) => kind switch
    {
        SocketSessionKind.TcpServer => new TouchSocketTcpServerSession(settings),
        SocketSessionKind.TcpClient => new TouchSocketTcpClientSession(settings),
        SocketSessionKind.Udp => new TouchSocketUdpSession(settings),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "未知的网络调试会话类型"),
    };
}