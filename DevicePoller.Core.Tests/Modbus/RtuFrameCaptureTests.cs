using DevicePoller.Core.Client;
using DevicePoller.Core.Logging;
using DevicePoller.Core.Modbus;
using DevicePoller.Core.Tests.TestDoubles;
using FluentModbus;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DevicePoller.Core.Tests.Modbus;

/// <summary>RTU 原始帧采集：收发字节归属到发起请求的记录</summary>
public sealed class RtuFrameCaptureTests
{
    private static readonly byte[] Request = [0x01, 0x03, 0x00, 0x00, 0x00, 0x01, 0x84, 0x0A];
    private static readonly byte[] Response = RtuOverTcpSlave.WithCrc(0x01, 0x03, 0x02, 0x12, 0x34);

    private static ModbusRtuClient Client(byte[] response)
    {
        var client = new ModbusRtuClient();
        client.Initialize(new TappingRtuSerialPort(new FakeRtuPort(response)), ModbusEndianness.BigEndian);
        return client;
    }

    [Fact]
    public void 采集中的请求记下完整收发帧_分片读取按顺序拼接()
    {
        var client = Client(Response);
        using var capture = FrameCapture.Begin();

        client.ReadHoldingRegisters<ushort>(1, 0, 1).ToArray();

        Assert.Equal(Request, capture.Sent);
        Assert.Equal(Response, capture.Received);
    }

    [Fact]
    public void 超时请求也保留已发出的帧()
    {
        var client = Client([]);
        using var capture = FrameCapture.Begin();

        Assert.ThrowsAny<Exception>(() => client.ReadHoldingRegisters<ushort>(1, 0, 1).ToArray());

        Assert.Equal(Request, capture.Sent);
        Assert.Empty(capture.Received);
    }

    [Fact]
    public void 未开始采集时照常读写()
    {
        var value = Client(Response).ReadHoldingRegisters<ushort>(1, 0, 1).ToArray()[0];

        Assert.Equal(0x1234, value);
        Assert.Null(FrameCapture.Current);
    }

    [Fact]
    public void 订阅时记录携带帧_无订阅时不采集()
    {
        var port = new TappingRtuSerialPort(new FakeRtuPort(Response));
        port.Open();
        var capturedWhileIdle = false;
        var stub = new StubProtocolClient
        {
            OnRead = () =>
            {
                capturedWhileIdle |= FrameCapture.Current is not null;
                port.Write(Request, 0, Request.Length);
                port.Read(new byte[2], 0, 2);
            },
        };
        var hub = new CommunicationTraceHub();
        var records = new List<CommunicationRecord>();
        var client = new LoggingProtocolClient(stub, NullLogger.Instance, connectionName: "PLC-A", traceHub: hub);

        client.ReadHoldingRegisters(1, 0, 1);
        Assert.False(capturedWhileIdle);

        using var subscription = hub.Subscribe("PLC-A", records.Add);
        client.ReadHoldingRegisters(1, 0, 1);

        var record = Assert.Single(records);
        Assert.Equal(Request, record.Sent);
        Assert.NotEmpty(record.Received!);
        Assert.Null(FrameCapture.Current);
    }
}
