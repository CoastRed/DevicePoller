using DevicePoller.Core.Client;
using DevicePoller.Core.Tests.TestDoubles;
using Microsoft.Extensions.Logging;
using System.Net.Sockets;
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

    [Fact]
    public void 重连失败_记录Error与中断Warning并抛出重连异常()
    {
        var logger = new CapturingLogger();
        var resilient = new ResilientProtocolClient(stub, logger, "PLC-B");
        resilient.Connect();
        stub.FailReadHoldingTimes = 1;
        stub.ReadHoldingException = new IOException("连接已断开");
        stub.FailConnectTimes = 1;
        stub.ConnectException = new SocketException(10061);

        Assert.Throws<SocketException>(() => resilient.ReadHoldingRegisters(1, 0, 1));

        Assert.Contains(logger.Entries, entry => entry.Level == LogLevel.Warning && entry.Message.Contains("连接中断") && entry.Message.Contains("连接=PLC-B"));
        Assert.Contains(logger.Entries, entry => entry.Level == LogLevel.Error && entry.Message.Contains("自动重连失败") && entry.Exception is SocketException);
    }

    [Fact]
    public void 操作前检测到断线且透明重连失败_记录Warning并抛出()
    {
        var logger = new CapturingLogger();
        var resilient = new ResilientProtocolClient(stub, logger, "PLC-C");
        resilient.Connect();
        stub.IsConnectedValue = false;
        stub.FailConnectTimes = 1;

        Assert.Throws<IOException>(() => resilient.ReadHoldingRegisters(1, 0, 1));

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Contains("透明重连失败", entry.Message);
        Assert.Contains("连接=PLC-C", entry.Message);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void 写操作超时或断线_不重发并报告结果未知(bool timeout)
    {
        client.Connect();
        stub.FailWriteTimes = 1;
        stub.WriteException = timeout ? new TimeoutException() : new IOException("连接已断开");

        var error = Assert.Throws<WriteOutcomeUnknownException>(() => client.WriteSingleRegister(1, 0, 1));

        Assert.Same(stub.WriteException, error.InnerException);
        Assert.Equal(1, stub.TotalOperations);
        // 连接立即重建，界面的已连接状态保持可信
        Assert.True(client.IsConnected);
        client.ReadHoldingRegisters(1, 0, 1);
        Assert.Equal(2, stub.ConnectCount);
    }

    [Fact]
    public void 写操作发出前连接失败_按原异常抛出()
    {
        client.Connect();
        stub.IsConnectedValue = false;
        stub.FailConnectTimes = 1;

        Assert.Throws<IOException>(() => client.WriteSingleCoil(1, 0, true));

        Assert.Equal(0, stub.TotalOperations);
    }

    public void Dispose()
    {
        client.Dispose();
    }
}
