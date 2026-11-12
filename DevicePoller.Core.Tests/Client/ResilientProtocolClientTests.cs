using DevicePoller.Core.Client;
using DevicePoller.Core.Tests.TestDoubles;
using Xunit;

namespace DevicePoller.Core.Tests.Client;

public sealed class ResilientProtocolClientTests : IDisposable
{
    private readonly StubProtocolClient stub = new();
    private readonly ResilientProtocolClient client;

    public ResilientProtocolClientTests()
    {
        client = new ResilientProtocolClient(stub);
    }

    [Fact]
    public void 并发调用应串行化_峰值并发不超过1()
    {
        stub.OperationDelayMilliseconds = 20;
        client.Connect();

        Parallel.For(0, 8, _ => client.ReadHoldingRegisters(1, 0, 1));

        Assert.Equal(8, stub.TotalOperations);
        Assert.Equal(1, stub.MaxConcurrent);
    }

    [Fact]
    public void 读写遇连接异常_断线重连一次后重试成功()
    {
        client.Connect();
        stub.FailReadHoldingTimes = 1;
        stub.ReadHoldingException = new IOException("连接已断开");
        stub.HoldingRegisterResults.Enqueue([0x1234]);

        var result = client.ReadHoldingRegisters(1, 0, 1);

        Assert.Equal((ushort)0x1234, result[0]);
        Assert.Equal(1, stub.DisconnectCount);
        Assert.Equal(2, stub.ConnectCount);
    }

    [Fact]
    public void 操作前检测到断线_自动重连后正常读取()
    {
        client.Connect();
        stub.IsConnectedValue = false;
        stub.HoldingRegisterResults.Enqueue([5]);

        var result = client.ReadHoldingRegisters(1, 0, 1);

        Assert.Equal((ushort)5, result[0]);
        Assert.Equal(2, stub.ConnectCount);
    }

    [Fact]
    public void 重试后仍失败_抛出重试产生的异常()
    {
        client.Connect();
        stub.FailReadHoldingTimes = 5;
        stub.ReadHoldingException = new IOException("连接已断开");

        Assert.Throws<IOException>(() => client.ReadHoldingRegisters(1, 0, 1));
        Assert.Equal(2, stub.TotalOperations);
    }

    [Fact]
    public void 未显式连接时操作_抛出未连接异常且不自动连接()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => client.ReadHoldingRegisters(1, 0, 1));

        Assert.Contains("未建立连接", ex.Message);
        Assert.Equal(0, stub.ConnectCount);
    }

    [Fact]
    public void 显式断开后操作_不再自动重连()
    {
        client.Connect();
        client.Disconnect();

        Assert.Throws<InvalidOperationException>(() => client.ReadHoldingRegisters(1, 0, 1));

        Assert.Equal(1, stub.ConnectCount);
    }

    [Fact]
    public void 非连接类异常_不触发重连与重试()
    {
        client.Connect();
        stub.FailReadHoldingTimes = 1;
        stub.ReadHoldingException = new InvalidOperationException("协议异常");

        Assert.Throws<InvalidOperationException>(() => client.ReadHoldingRegisters(1, 0, 1));

        Assert.Equal(1, stub.TotalOperations);
        Assert.Equal(1, stub.ConnectCount);
        Assert.Equal(0, stub.DisconnectCount);
    }

    [Fact]
    public void 断开连接成功后_IsConnected为false()
    {
        client.Connect();
        Assert.True(client.IsConnected);

        client.Disconnect();
        Assert.False(client.IsConnected);
    }

    public void Dispose()
    {
        client.Dispose();
    }
}
