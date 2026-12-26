using DevicePoller.Core.Client;
using DevicePoller.Core.Logging;
using DevicePoller.Core.Tests.TestDoubles;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DevicePoller.Core.Tests.Client;

/// <summary>通讯记录：有订阅时按请求产生记录，字段与功能码对应</summary>
public sealed class CommunicationTraceTests
{
    private readonly StubProtocolClient _stub = new();
    private readonly CommunicationTraceHub _hub = new();
    private readonly List<CommunicationRecord> _records = [];
    private readonly LoggingProtocolClient _client;

    public CommunicationTraceTests()
    {
        _client = new LoggingProtocolClient(_stub, NullLogger.Instance, connectionName: "PLC-A", traceHub: _hub);
    }

    [Fact]
    public void 读写各记录一条_功能码与数量正确()
    {
        using var subscription = _hub.Subscribe("PLC-A", _records.Add);

        _client.ReadCoils(1, 0, 3);
        _client.ReadDiscreteInputs(1, 0, 1);
        _client.ReadHoldingRegisters(2, 10, 4);
        _client.ReadInputRegisters(1, 0, 1);
        _client.WriteSingleCoil(1, 5, true);
        _client.WriteMultipleCoils(1, 0, [true, false]);
        _client.WriteSingleRegister(1, 7, 9);
        _client.WriteMultipleRegisters(1, 0, [1, 2, 3]);

        Assert.Equal([1, 2, 3, 4, 5, 15, 6, 16], _records.Select(r => (int)r.Function));
        Assert.Equal([3, 1, 4, 1, 1, 2, 1, 3], _records.Select(r => r.Count));
        var holding = _records[2];
        Assert.Equal((2, (ushort)10, "PLC-A", false), (holding.SlaveId, holding.Address, holding.Connection, holding.IsWrite));
        Assert.All(_records, r => Assert.Null(r.Error));
        Assert.True(_records[4].IsWrite);
    }

    [Fact]
    public void 失败请求记录错误消息且异常原样抛出()
    {
        using var subscription = _hub.Subscribe("PLC-A", _records.Add);
        _stub.FailReadHoldingTimes = 1;
        _stub.ReadHoldingException = new TimeoutException("无响应");

        Assert.Throws<TimeoutException>(() => _client.ReadHoldingRegisters(1, 0, 1));

        var record = Assert.Single(_records);
        Assert.Equal("无响应", record.Error);
        Assert.Null(record.ExceptionCode);
    }

    [Fact]
    public void 本连接无订阅或已退订时不产生记录()
    {
        using var other = _hub.Subscribe("PLC-B", _records.Add);
        _client.ReadCoils(1, 0, 1);
        _hub.Subscribe("PLC-A", _records.Add).Dispose();
        _client.ReadCoils(1, 0, 1);

        Assert.Empty(_records);
        Assert.False(_hub.IsActive("PLC-A"));
    }
}
