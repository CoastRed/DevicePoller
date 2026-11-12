using System.Net;
using System.Net.Sockets;
using DevicePoller.Core.Modbus;
using FluentModbus;
using Xunit;

namespace DevicePoller.Core.Tests.Modbus;

/// <summary>
/// 基于 FluentModbus 内存 TCP 从站的回环验证：
/// 本地起 ModbusTcpServer，客户端走完整协议栈读写，覆盖 TCP 链路
/// </summary>
public sealed class ModbusProtocolClientTests : IDisposable
{
    private const byte UnitId = 1;
    private const ushort WriteAddress = 100;

    private readonly ModbusTcpServer server;
    private readonly ModbusProtocolClient client;

    public ModbusProtocolClientTests()
    {
        server = new ModbusTcpServer();
        server.AddUnit(UnitId);

        // 探测一个空闲端口再释放，供服务器绑定
        var port = GetFreePort();
        server.Start(new IPEndPoint(IPAddress.Loopback, port));

        var settings = new ModbusConnectionSettings
        {
            Transport = ModbusTransport.Tcp,
            Host = IPAddress.Loopback.ToString(),
            Port = port,
            TimeoutMilliseconds = 2000,
        };
        client = new ModbusProtocolClient(settings);
        client.Connect();
    }

    [Fact]
    public void Connect_应建立连接并可断开()
    {
        Assert.True(client.IsConnected);

        client.Disconnect();
        Assert.False(client.IsConnected);
    }

    [Fact]
    public void WriteSingleRegister_写入后回读一致()
    {
        client.WriteSingleRegister(UnitId, WriteAddress, 0xABCD);

        Assert.Equal((ushort)0xABCD, client.ReadHoldingRegisters(UnitId, WriteAddress, 1)[0]);
    }

    [Fact]
    public void WriteMultipleRegisters_写入后回读一致()
    {
        // FluentModbus 批量写会就地改写输入数组（转为上线字节序），传入独立数组避免污染断言基准
        client.WriteMultipleRegisters(UnitId, WriteAddress, new ushort[] { 1, 2, 3, 4, 5 });

        Assert.Equal(new ushort[] { 1, 2, 3, 4, 5 }, client.ReadHoldingRegisters(UnitId, WriteAddress, 5));
    }

    [Fact]
    public void ReadHoldingRegisters_服务端预置值可被读取()
    {
        // 服务端缓冲按主机字节序存储，按字节预置上线序列 [12 34]，客户端按大端读得 0x1234
        var rawBuffer = server.GetHoldingRegisterBuffer<byte>(UnitId);
        rawBuffer[400] = 0x12;
        rawBuffer[401] = 0x34;

        Assert.Equal((ushort)0x1234, client.ReadHoldingRegisters(UnitId, 200, 1)[0]);
    }

    [Fact]
    public void WriteSingleCoil_写入后回读一致()
    {
        client.WriteSingleCoil(UnitId, 5, true);

        Assert.True(client.ReadCoils(UnitId, 5, 1)[0]);
    }

    [Fact]
    public void WriteMultipleCoils_写入后回读一致()
    {
        var expected = new[] { true, false, true, true };

        client.WriteMultipleCoils(UnitId, 30, expected);

        Assert.Equal(expected, client.ReadCoils(UnitId, 30, (ushort)expected.Length));
    }

    [Fact]
    public void 未连接时调用读写_应抛出InvalidOperationException()
    {
        client.Disconnect();

        Assert.Throws<InvalidOperationException>(() => client.ReadHoldingRegisters(UnitId, 0, 1));
    }

    // Modbus 线圈/离散输入区为只读语义的服务端区域，客户端无法通过写入验证，
    // 仅验证读取链路可用（返回请求数量且无异常）
    [Fact]
    public void ReadDiscreteInputs_与ReadInputRegisters_读取链路可用()
    {
        Assert.Equal(3, client.ReadDiscreteInputs(UnitId, 0, (ushort)3).Length);
        Assert.Equal(4, client.ReadInputRegisters(UnitId, 0, (ushort)4).Length);
    }

public void Dispose()
    {
        client.Dispose();
        server.Stop();
        server.Dispose();
    }

    private static int GetFreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            return ((IPEndPoint)listener.LocalEndpoint).Port;
        }
        finally
        {
            listener.Stop();
        }
    }
}




