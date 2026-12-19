using System.Net;
using DevicePoller.Core.Messaging;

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

    /// <summary>UDP 实际绑定地址：本机地址为回环而目标在其它主机时改为 0.0.0.0</summary>
    public string UdpBindHost => ResolveUdpBindHost(LocalHost, RemoteHost);

    /// <summary>
    /// 计算 UDP 绑定地址。Linux（Android）不允许绑定回环地址的 socket 向非回环地址发送，
    /// 否则 sendto 直接返回 EINVAL（Invalid argument）；Windows 虽不报错但同样到不了目标，因此统一改绑任意地址
    /// </summary>
    public static string ResolveUdpBindHost(string? localHost, string? remoteHost)
    {
        var localIsLoopback = IPAddress.TryParse(localHost, out var local) && IPAddress.IsLoopback(local);
        var remoteIsLoopback = IPAddress.TryParse(remoteHost, out var remote) && IPAddress.IsLoopback(remote);
        if (string.IsNullOrWhiteSpace(localHost))
        {
            return IPAddress.Any.ToString();
        }

        return localIsLoopback && !remoteIsLoopback ? IPAddress.Any.ToString() : localHost;
    }

    /// <summary>收发内容按十六进制解析与显示</summary>
    public bool UseHex { get; init; }

    /// <summary>文本收发字符编码（默认 UTF-8，支持 GBK/ASCII）</summary>
    public TextEncodingKind TextEncoding { get; init; } = TextEncodingKind.Utf8;

    /// <summary>发送附加校验模式</summary>
    public SendChecksumMode ChecksumMode { get; init; }

    /// <summary>发送附加结束符模式</summary>
    public SendTerminatorMode TerminatorMode { get; init; }

    /// <summary>发送自定义尾串（按编码模式解析，附加在最后且不参与校验）</summary>
    public string CustomSuffix { get; init; } = string.Empty;
}