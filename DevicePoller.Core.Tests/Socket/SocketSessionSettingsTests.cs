using DevicePoller.Core.Socket;
using Xunit;

namespace DevicePoller.Core.Tests.Socket;

/// <summary>UDP 绑定地址计算：绑定回环地址的 socket 无法向其它主机发送（Android 上 sendto 返回 Invalid argument）</summary>
public sealed class SocketSessionSettingsTests
{
    [Theory]
    [InlineData("127.0.0.1", "10.0.2.2", "0.0.0.0")]
    [InlineData("127.0.0.1", "192.168.1.20", "0.0.0.0")]
    [InlineData("127.0.0.1", "example.com", "0.0.0.0")]
    [InlineData("", "10.0.2.2", "0.0.0.0")]
    [InlineData(null, "10.0.2.2", "0.0.0.0")]
    [InlineData("127.0.0.1", "127.0.0.1", "127.0.0.1")]
    [InlineData("0.0.0.0", "10.0.2.2", "0.0.0.0")]
    [InlineData("192.168.1.10", "10.0.2.2", "192.168.1.10")]
    public void UDP绑定地址_本机回环且目标非回环时改绑任意地址(string? localHost, string remoteHost, string expected)
    {
        Assert.Equal(expected, SocketSessionSettings.ResolveUdpBindHost(localHost, remoteHost));
        Assert.Equal(expected, new SocketSessionSettings { LocalHost = localHost ?? string.Empty, RemoteHost = remoteHost }.UdpBindHost);
    }
}