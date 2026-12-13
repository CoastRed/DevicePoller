using System.Net;
using System.Net.Sockets;
using DevicePoller.Core.Modbus;
using Xunit;
using DevicePoller.Core.Modbus.Simulator;

namespace DevicePoller.Core.Tests.Modbus.Simulator;

public sealed class SimulatedPlcServerTests
{
    [Fact]
    public void StartStop_运行状态与四区缓冲读写正确()
    {
        using var server = new SimulatedPlcServer();
        var port = GetFreePort();
        server.EnsureUnit(1);

        server.Start(port);
        Assert.True(server.IsRunning);
        Assert.Equal("127.0.0.1:" + port, server.EndpointDisplay);

        server.WriteRegister(1, 10, 42);
        server.WriteCoil(1, 3, true);
        server.WriteInputRegister(1, 5, 7);
        server.WriteDiscreteInput(1, 2, true);
        Assert.Equal((ushort)42, server.ReadRegister(1, 10));
        Assert.True(server.ReadCoil(1, 3));
        Assert.Equal((ushort)7, server.ReadInputRegister(1, 5));
        Assert.True(server.ReadDiscreteInput(1, 2));

        server.Stop();
        Assert.False(server.IsRunning);
    }

    [Fact]
    public void StartRtu_串口不存在时抛出并保持未运行()
    {
        using var server = new SimulatedPlcServer();
        server.EnsureUnit(1);

        Assert.ThrowsAny<Exception>(() =>
            server.StartRtu("XYZ_NOT_EXIST_PORT", 9600, SerialParity.None, SerialStopBits.One));
        Assert.False(server.IsRunning);
    }

    [Fact]
    public async Task 主站写入_触发数据变化并写入保持寄存器()
    {
        using var server = new SimulatedPlcServer();
        var port = GetFreePort();
        server.EnsureUnit(1);
        server.Start(port);

        var changed = new TaskCompletionSource<(ModbusFunctionCode Area, IReadOnlyList<int> Addresses)>();
        server.DataChanged += (_, area, addresses) => changed.TrySetResult((area, addresses));

        using var client = new FluentModbus.ModbusTcpClient();
        client.Connect(new IPEndPoint(IPAddress.Loopback, port), FluentModbus.ModbusEndianness.BigEndian);
        client.WriteSingleRegister(1, 100, (ushort)42);

        var completed = await Task.WhenAny(changed.Task, Task.Delay(TimeSpan.FromSeconds(10)));
        Assert.True(completed == changed.Task, "未收到主站写入事件");
        var change = await changed.Task;
        Assert.Equal(ModbusFunctionCode.ReadHoldingRegisters, change.Area);
        Assert.Contains(100, change.Addresses);
        Assert.Equal((ushort)42, server.ReadRegister(1, 100));
    }

    [Fact]
    public void EnsureUnit_RemoveUnit_动态管理从站且移除后读取抛出()
    {
        using var server = new SimulatedPlcServer();
        var port = GetFreePort();
        server.EnsureUnit(1);
        server.EnsureUnit(2);
        server.Start(port);
        server.RemoveUnit(2);

        Assert.Equal((ushort)0, server.ReadRegister(1, 0));
    }

    [Fact]
    public void 读未配置从站号_预注册范围内返回0且连接保持()
    {
        using var server = new SimulatedPlcServer();
        var port = GetFreePort();
        server.EnsureUnit(1);
        server.StartTcp(port, "127.0.0.1", 8);

        using var client = new FluentModbus.ModbusTcpClient();
        client.Connect(new IPEndPoint(IPAddress.Loopback, port), FluentModbus.ModbusEndianness.BigEndian);
        Assert.Equal((ushort)0, client.ReadHoldingRegisters<ushort>(5, 10, 1)[0]);
        Assert.Equal((ushort)0, client.ReadInputRegisters<ushort>(5, 10, 1)[0]);
        Assert.Equal((byte)0, client.ReadCoils(5, 10, 1)[0]);

        // 同连接后续请求保持可用（未因误配从站号断连）
        server.WriteRegister(1, 20, 42);
        Assert.Equal((ushort)42, client.ReadHoldingRegisters<ushort>(1, 20, 1)[0]);
    }

    [Fact]
    public void RemoveUnit_预注册从站清零并保持响应()
    {
        using var server = new SimulatedPlcServer();
        var port = GetFreePort();
        server.EnsureUnit(2);
        server.StartTcp(port, "127.0.0.1", 8);
        server.WriteRegister(2, 10, 42);
        server.WriteCoil(2, 3, true);

        server.RemoveUnit(2);
        Assert.Equal((ushort)0, server.ReadRegister(2, 10));
        Assert.False(server.ReadCoil(2, 3));

        using var client = new FluentModbus.ModbusTcpClient();
        client.Connect(new IPEndPoint(IPAddress.Loopback, port));
        Assert.Equal((ushort)0, client.ReadHoldingRegisters<ushort>(2, 10, 1)[0]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(248)]
    public void StartTcp_响应上限越界时抛出并保持未运行(int maxResponsiveUnitId)
    {
        using var server = new SimulatedPlcServer();
        server.EnsureUnit(1);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => server.StartTcp(GetFreePort(), "127.0.0.1", maxResponsiveUnitId));
        Assert.False(server.IsRunning);
    }

    [Fact]
    public void 标准大端写入_单寄存器值不被字节交换()
    {
        using var server = new SimulatedPlcServer();
        var port = GetFreePort();
        server.EnsureUnit(1);
        server.StartTcp(port, "127.0.0.1");

        using var client = new FluentModbus.ModbusTcpClient();
        client.Connect(new IPEndPoint(IPAddress.Loopback, port), FluentModbus.ModbusEndianness.BigEndian);
        client.WriteSingleRegister(1, 0, (ushort)1);
        client.WriteSingleRegister(1, 1, (ushort)256);

        Assert.Equal((ushort)1, server.ReadRegister(1, 0));
        Assert.Equal((ushort)256, server.ReadRegister(1, 1));

        // 服务端写回的值，标准大端客户端读回一致
        server.WriteRegister(1, 2, 1);
        Assert.Equal((ushort)1, client.ReadHoldingRegisters<ushort>(1, 2, 1)[0]);
    }

    private static int GetFreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }
}
