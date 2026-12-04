namespace DevicePoller.Core.Socket;

/// <summary>网络调试会话类型</summary>
public enum SocketSessionKind
{
    /// <summary>TCP 服务端（监听端口，接受多个客户端连接）</summary>
    TcpServer,

    /// <summary>TCP 客户端（连接远端服务器）</summary>
    TcpClient,

    /// <summary>UDP 会话（本机端口收发数据报）</summary>
    Udp,
}