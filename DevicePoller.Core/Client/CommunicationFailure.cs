using System.Net.Sockets;
using FluentModbus;

namespace DevicePoller.Core.Client;

/// <summary>通讯失败类别</summary>
public enum CommunicationFailureKind
{
    /// <summary>从站返回异常码，链路正常</summary>
    Protocol,

    /// <summary>请求超时，通常是单个从站无响应</summary>
    Timeout,

    /// <summary>端口或网络连接不可用</summary>
    Channel,

    /// <summary>其它错误</summary>
    Other,
}

/// <summary>按异常判定通讯失败类别</summary>
public static class CommunicationFailure
{
    public static CommunicationFailureKind Classify(Exception exception) => exception switch
    {
        ModbusException => CommunicationFailureKind.Protocol,
        TimeoutException => CommunicationFailureKind.Timeout,
        // TCP 读写超时表现为 IOException，内层 SocketException 为超时错误码
        IOException { InnerException: SocketException { SocketErrorCode: SocketError.TimedOut or SocketError.WouldBlock } }
            => CommunicationFailureKind.Timeout,
        IOException or SocketException or ObjectDisposedException or UnauthorizedAccessException
            => CommunicationFailureKind.Channel,
        _ => CommunicationFailureKind.Other,
    };
}
