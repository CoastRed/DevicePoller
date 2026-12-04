namespace DevicePoller.Core.Socket;

/// <summary>网络调试会话参数（TCP 监听/连接与 UDP 共用一份，按 Kind 取用）</summary>
public sealed record SocketSessionSettings
{
    /// <summary>会话类型，默认 TCP 客户端</summary>
    public SocketSessionKind Kind { get; init; } = SocketSessionKind.TcpClient;

    /// <summary>TCP：主机地址（服务端为监听地址，客户端为远端地址）</summary>
    public string Host { get; init; } = "127.0.0.1";

    /// <summary>TCP：端口（服务端为监听端口，客户端为远端端口）</summary>
    public int Port { get; init; } = 8080;

    /// <summary>UDP：本机绑定主机地址</summary>
    public string LocalHost { get; init; } = "127.0.0.1";

    /// <summary>UDP：本机绑定端口</summary>
    public int LocalPort { get; init; } = 8080;

    /// <summary>UDP：发送目标主机地址</summary>
    public string RemoteHost { get; init; } = "127.0.0.1";

    /// <summary>UDP：发送目标端口</summary>
    public int RemotePort { get; init; } = 8080;

    /// <summary>收发内容按十六进制解析与显示</summary>
    public bool UseHex { get; init; }

    /// <summary>定时发送周期（毫秒），0 表示不启用</summary>
    public int SendIntervalMilliseconds { get; init; }
}