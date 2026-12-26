using System.Net;
using System.Net.Sockets;
using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Modbus;
using FluentModbus;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DevicePoller.Core.Tests.Modbus;

/// <summary>四种字序下寄存器读写在线路上的实际数值（经工厂装配的完整客户端，对端为内存从站）</summary>
public sealed class WordOrderWireTests : IDisposable
{
    private const byte UnitId = 1;
    private const ushort Address = 20;
    private static readonly ushort[] Values = [0x0102, 0x0304, 0x0506, 0x0708];

    private readonly ModbusTcpServer _server = new();
    private readonly int _port;

    public WordOrderWireTests()
    {
        _server.AddUnit(UnitId);
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        _port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        _server.Start(new IPEndPoint(IPAddress.Loopback, _port));
    }

    public static TheoryData<RegisterWordOrder, int, int[]> Cases()
    {
        int[] plain = [0x0102, 0x0304, 0x0506, 0x0708];
        int[] swapped = [0x0201, 0x0403, 0x0605, 0x0807];
        var data = new TheoryData<RegisterWordOrder, int, int[]>();
        foreach (var block in new[] { 0, 1, 2, 4 })
        {
            data.Add(RegisterWordOrder.ABCD, block, plain);
            // BADC 对每个寄存器交换字节，与分块宽度无关
            data.Add(RegisterWordOrder.BADC, block, swapped);
        }

        data.Add(RegisterWordOrder.CDAB, 0, plain);
        data.Add(RegisterWordOrder.CDAB, 1, plain);
        data.Add(RegisterWordOrder.CDAB, 2, [0x0304, 0x0102, 0x0708, 0x0506]);
        data.Add(RegisterWordOrder.CDAB, 4, [0x0304, 0x0102, 0x0708, 0x0506]);
        data.Add(RegisterWordOrder.DCBA, 0, plain);
        data.Add(RegisterWordOrder.DCBA, 1, plain);
        data.Add(RegisterWordOrder.DCBA, 2, [0x0403, 0x0201, 0x0807, 0x0605]);
        data.Add(RegisterWordOrder.DCBA, 4, [0x0807, 0x0605, 0x0403, 0x0201]);
        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void 批量写保持寄存器的线上数值(RegisterWordOrder order, int blockRegisters, int[] expected)
    {
        using var client = Connect(order);
        var input = (ushort[])Values.Clone();

        client.WriteMultipleRegisters(UnitId, Address, input, blockRegisters);

        Assert.Equal(expected, ReadWire(_server.GetHoldingRegisterBuffer<byte>(UnitId)));
        Assert.Equal(Values, input);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void 读保持与输入寄存器按字序还原(RegisterWordOrder order, int blockRegisters, int[] expected)
    {
        WriteWire(_server.GetHoldingRegisterBuffer<byte>(UnitId));
        WriteWire(_server.GetInputRegisterBuffer<byte>(UnitId));
        using var client = Connect(order);

        var holding = client.ReadHoldingRegisters(UnitId, Address, 4, blockRegisters);
        var input = client.ReadInputRegisters(UnitId, Address, 4, blockRegisters);

        Assert.Equal(expected, holding.Select(v => (int)v));
        Assert.Equal(expected, input.Select(v => (int)v));
    }

    [Theory]
    [InlineData(RegisterWordOrder.ABCD, 0x1234)]
    [InlineData(RegisterWordOrder.BADC, 0x3412)]
    [InlineData(RegisterWordOrder.CDAB, 0x1234)]
    [InlineData(RegisterWordOrder.DCBA, 0x1234)]
    public void 单寄存器写的线上数值(RegisterWordOrder order, int expected)
    {
        using var client = Connect(order);

        client.WriteSingleRegister(UnitId, Address, 0x1234);

        Assert.Equal(expected, ReadWire(_server.GetHoldingRegisterBuffer<byte>(UnitId))[0]);
    }

    [Fact]
    public void 线圈读写不受字序影响()
    {
        using var client = Connect(RegisterWordOrder.BADC);
        bool[] expected = [true, false, true, true, false, false, true, false, true];

        client.WriteMultipleCoils(UnitId, 3, expected);
        client.WriteSingleCoil(UnitId, 40, true);

        Assert.Equal(expected, client.ReadCoils(UnitId, 3, (ushort)expected.Length));
        Assert.True(client.ReadCoils(UnitId, 40, 1)[0]);
    }

    public void Dispose()
    {
        _server.Stop();
        _server.Dispose();
    }

    private IProtocolClient Connect(RegisterWordOrder order)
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

    // 从站缓冲按线上字节顺序存放：高字节在前
    private static int[] ReadWire(Span<byte> buffer)
    {
        var result = new int[4];
        for (var i = 0; i < 4; i++)
        {
            result[i] = (buffer[(Address + i) * 2] << 8) | buffer[(Address + i) * 2 + 1];
        }

        return result;
    }

    private static void WriteWire(Span<byte> buffer)
    {
        for (var i = 0; i < 4; i++)
        {
            buffer[(Address + i) * 2] = (byte)(Values[i] >> 8);
            buffer[(Address + i) * 2 + 1] = (byte)Values[i];
        }
    }
}
