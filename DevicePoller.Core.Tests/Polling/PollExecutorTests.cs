using System.Net;
using System.Net.Sockets;
using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Client;
using DevicePoller.Core.Modbus;
using DevicePoller.Core.Polling;
using FluentModbus;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using ModbusFunctionCode = DevicePoller.Core.Modbus.ModbusFunctionCode;

namespace DevicePoller.Core.Tests.Polling;

/// <summary>合并读取的结果与逐点读取一致；非法地址只影响对应点位</summary>
public sealed class PollExecutorTests : IDisposable
{
    private readonly ModbusTcpServer _server = new();
    private readonly int _port;
    private int _requests;
    private int _illegalAddress = -1;

    public PollExecutorTests()
    {
        _server.AddUnit(1);
        _server.RequestValidator = (_, _, address, quantity) =>
        {
            Interlocked.Increment(ref _requests);
            return address <= _illegalAddress && _illegalAddress < address + quantity
                ? ModbusExceptionCode.IllegalDataAddress
                : ModbusExceptionCode.OK;
        };
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        _port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        _server.Start(new IPEndPoint(IPAddress.Loopback, _port));

        var buffer = _server.GetHoldingRegisterBuffer<byte>(1);
        for (var i = 0; i < 400; i++)
        {
            buffer[i] = (byte)((i * 37) + 11);
        }
    }

    [Theory]
    [InlineData(RegisterWordOrder.ABCD)]
    [InlineData(RegisterWordOrder.BADC)]
    [InlineData(RegisterWordOrder.CDAB)]
    [InlineData(RegisterWordOrder.DCBA)]
    public async Task 四种字序下合并读取与逐点类型化读取结果一致(RegisterWordOrder order)
    {
        using var client = Connect(order);
        RegisterDataType[] types =
        [
            RegisterDataType.Int16, RegisterDataType.UInt16, RegisterDataType.Int32, RegisterDataType.UInt32,
            RegisterDataType.Float32, RegisterDataType.Int64, RegisterDataType.UInt64, RegisterDataType.Float64,
        ];
        var points = new List<PollPointSpec>();
        ushort address = 0;
        foreach (var type in types)
        {
            points.Add(new PollPointSpec(1, ModbusFunctionCode.ReadHoldingRegisters, address, type));
            address += (ushort)RegisterDataTypeInfo.RegisterCount(type);
        }

        var results = await new PollExecutor(order, new PollReadOptions()).ReadAsync(client, points.ToArray(), p => p, CancellationToken.None);

        Assert.Equal(1, _requests);
        foreach (var result in results)
        {
            var expected = await client.ReadHoldingRegistersAsync(1, result.Point.Address, (ushort)result.Point.Width, result.Point.Width);
            Assert.Null(result.Error);
            Assert.Equal(expected, result.Value!.Registers);
        }
    }

    [Fact]
    public async Task 线圈合并读取按地址取位()
    {
        using var client = Connect();
        client.WriteSingleCoil(1, 3, true);
        _requests = 0;
        var points = Enumerable.Range(0, 6)
            .Select(i => new PollPointSpec(1, ModbusFunctionCode.ReadCoils, (ushort)i, RegisterDataType.Bool))
            .ToArray();

        var results = await new PollExecutor(RegisterWordOrder.ABCD, new PollReadOptions()).ReadAsync(client, points, p => p, CancellationToken.None);

        Assert.Equal(1, _requests);
        Assert.Equal([false, false, false, true, false, false], results.Select(r => r.Value!.Bit));
    }

    [Fact]
    public async Task 块内有非法地址时退回逐点读取且下一轮直接逐点()
    {
        using var client = Connect();
        _illegalAddress = 2;
        var points = Enumerable.Range(0, 5)
            .Select(i => new PollPointSpec(1, ModbusFunctionCode.ReadHoldingRegisters, (ushort)i, RegisterDataType.Int16))
            .ToArray();
        var executor = new PollExecutor(RegisterWordOrder.ABCD, new PollReadOptions());

        var first = await executor.ReadAsync(client, points, p => p, CancellationToken.None);
        var firstRequests = _requests;
        await executor.ReadAsync(client, points, p => p, CancellationToken.None);

        Assert.Equal([true, true, false, true, true], first.Select(r => r.Error is null));
        Assert.Equal(1 + 5, firstRequests);
        Assert.Equal(firstRequests + 5, _requests);
    }

    public void Dispose()
    {
        _server.Stop();
        _server.Dispose();
    }

    private IProtocolClient Connect(RegisterWordOrder order = RegisterWordOrder.ABCD)
    {
        var client = new ModbusProtocolClientFactory(NullLoggerFactory.Instance).Create(new ModbusConnectionSettings
        {
            Host = IPAddress.Loopback.ToString(),
            Port = _port,
            TimeoutMilliseconds = 2000,
            RegisterWordOrder = order,
        });
        client.Connect();
        return client;
    }
}
