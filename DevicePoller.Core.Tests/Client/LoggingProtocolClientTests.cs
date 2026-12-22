using DevicePoller.Core.Client;
using DevicePoller.Core.Tests.TestDoubles;
using Microsoft.Extensions.Logging;
using Xunit;

namespace DevicePoller.Core.Tests.Client;

public sealed class LoggingProtocolClientTests
{
    private readonly StubProtocolClient stub = new();
    private readonly CapturingLogger logger = new();
    private readonly LoggingProtocolClient client;

    public LoggingProtocolClientTests()
    {
        client = new LoggingProtocolClient(stub, logger, connectionName: "PLC-A");
    }

    [Fact]
    public void 读取失败_记录Warning并原样抛出()
    {
        stub.FailReadHoldingTimes = 1;
        var expected = new IOException("超时");
        stub.ReadHoldingException = expected;

        var actual = Assert.Throws<IOException>(() => client.ReadHoldingRegisters(1, 100, 4));

        Assert.Same(expected, actual);
        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Same(expected, entry.Exception);
        Assert.Contains("读保持寄存器失败", entry.Message);
        Assert.Contains("连接=PLC-A", entry.Message);
        Assert.Contains("从站=1", entry.Message);
        Assert.Contains("地址=100", entry.Message);
        Assert.Contains("数量=4", entry.Message);
    }

    [Fact]
    public void 同一失败在限流窗口内只记录一次()
    {
        stub.FailReadHoldingTimes = 3;
        stub.ReadHoldingException = new IOException("超时");

        for (var i = 0; i < 3; i++)
        {
            Assert.Throws<IOException>(() => client.ReadHoldingRegisters(1, 0, 1));
        }

        Assert.Single(logger.Entries);
    }

    [Fact]
    public void 不同异常消息不受彼此限流影响()
    {
        stub.FailReadHoldingTimes = 2;
        stub.ReadHoldingException = new IOException("超时");
        Assert.Throws<IOException>(() => client.ReadHoldingRegisters(1, 0, 1));
        stub.ReadHoldingException = new IOException("连接已断开");
        Assert.Throws<IOException>(() => client.ReadHoldingRegisters(1, 0, 1));

        Assert.Equal(2, logger.Entries.Count);
    }

    [Fact]
    public void 成功读取记录为Debug并带连接名与参数()
    {
        stub.HoldingRegisterResults.Enqueue([0x1234]);

        var result = client.ReadHoldingRegisters(2, 10, 1);

        Assert.Equal((ushort)0x1234, result[0]);
        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Debug, entry.Level);
        Assert.Contains("读保持寄存器", entry.Message);
        Assert.Contains("连接=PLC-A", entry.Message);
        Assert.Contains("从站=2", entry.Message);
        Assert.Contains("地址=10", entry.Message);
    }

    [Fact]
    public void 写入成功记录Debug并带值()
    {
        client.WriteSingleRegister(1, 5, 0x0A);
        Assert.Equal(LogLevel.Debug, Assert.Single(logger.Entries).Level);
        Assert.Contains("值=10", logger.Entries[0].Message);
    }

    [Fact]
    public void 连接失败记录Warning_连接成功记录Information()
    {
        stub.FailConnectTimes = 1;
        stub.ConnectException = new TimeoutException("连接超时");

        Assert.Throws<TimeoutException>(() => client.Connect());
        client.Connect();

        Assert.Equal(2, logger.Entries.Count);
        Assert.Equal(LogLevel.Warning, logger.Entries[0].Level);
        Assert.Contains("连接失败", logger.Entries[0].Message);
        Assert.Equal(LogLevel.Information, logger.Entries[1].Level);
        Assert.Contains("建立连接", logger.Entries[1].Message);
        Assert.Contains("连接=PLC-A", logger.Entries[1].Message);
    }
}