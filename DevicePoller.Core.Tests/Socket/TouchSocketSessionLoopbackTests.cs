using DevicePoller.Core.Socket;
using DevicePoller.Core.Socket.TouchSocket;
using Xunit;

namespace DevicePoller.Core.Tests.Socket;

/// <summary>TouchSocket 会话本机回环集成测试（固定端口，冲突概率低）</summary>
public sealed class TouchSocketSessionLoopbackTests
{
    private const int TcpPort = 27888;
    private const int UdpPort = 27890;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    /// <summary>等待任务完成，超时直接失败（避开 TouchSocket 的 WaitAsync 扩展歧义）</summary>
    private static async Task<T> WaitLoopAsync<T>(Task<T> task)
    {
        var completed = await Task.WhenAny(task, Task.Delay(Timeout)).ConfigureAwait(false);
        if (completed != task)
        {
            throw new TimeoutException("等待回环数据超时");
        }

        return await task.ConfigureAwait(false);
    }

    [Fact]
    public async Task TCP服务端与客户端_本机回环收发数据()
    {
        var factory = new TouchSocketSessionFactory();
        await using var server = factory.Create(
            SocketSessionKind.TcpServer,
            new SocketSessionSettings { Kind = SocketSessionKind.TcpServer, Host = "127.0.0.1", Port = TcpPort });
        await using var client = factory.Create(
            SocketSessionKind.TcpClient,
            new SocketSessionSettings { Kind = SocketSessionKind.TcpClient, Host = "127.0.0.1", Port = TcpPort });

        var serverReceived = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var clientReceived = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var clientConnected = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        server.DataReceived += (_, e) => serverReceived.TrySetResult(e.Data);
        client.DataReceived += (_, e) => clientReceived.TrySetResult(e.Data);
        server.StateChanged += (_, e) =>
        {
            if (e.IsConnected)
            {
                clientConnected.TrySetResult(true);
            }
        };

        await server.StartAsync(CancellationToken.None);
        await client.StartAsync(CancellationToken.None);
        await WaitLoopAsync(clientConnected.Task);

        await client.SendAsync([0x01, 0x02, 0x03], null, CancellationToken.None);
        var received = await WaitLoopAsync(serverReceived.Task);
        Assert.Equal(new byte[] { 0x01, 0x02, 0x03 }, received);

        await server.SendAsync([0xAA], null, CancellationToken.None);
        var echoed = await WaitLoopAsync(clientReceived.Task);
        Assert.Equal(new byte[] { 0xAA }, echoed);

        Assert.True(client.IsRunning);
        await client.StopAsync();
        Assert.False(client.IsRunning);
    }

    [Fact]
    public async Task UDP会话_本机回环收发数据报()
    {
        var factory = new TouchSocketSessionFactory();
        await using var session = factory.Create(
            SocketSessionKind.Udp,
            new SocketSessionSettings
            {
                Kind = SocketSessionKind.Udp,
                LocalHost = "127.0.0.1",
                LocalPort = UdpPort,
                RemoteHost = "127.0.0.1",
                RemotePort = UdpPort,
            });

        var received = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        session.DataReceived += (_, e) => received.TrySetResult(e.Data);

        await session.StartAsync(CancellationToken.None);
        Assert.True(session.IsRunning);

        await session.SendAsync([0xDE, 0xAD], null, CancellationToken.None);
        var data = await WaitLoopAsync(received.Task);
        Assert.Equal(new byte[] { 0xDE, 0xAD }, data);

        await session.StopAsync();
        Assert.False(session.IsRunning);
    }
}