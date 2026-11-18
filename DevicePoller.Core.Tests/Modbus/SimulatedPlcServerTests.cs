using System.Net;
using System.Net.Sockets;
using DevicePoller.Core.Modbus;
using FmFunctionCode = FluentModbus.ModbusFunctionCode;
using Xunit;

namespace DevicePoller.Core.Tests.Modbus;

public sealed class SimulatedPlcServerTests
{
    #region 请求钩子（自动登记）

    [Fact]
    public void HandleRequest_未覆盖范围触发自动登记()
    {
        var server = new SimulatedPlcServer();
        (byte Unit, ModbusFunctionCode Area, ushort Start, ushort Count) notified = default;
        server.SegmentAutoAdded += (unit, area, start, count) => notified = (unit, area, start, count);
        server.EnsureUnit(1);

        Assert.Equal(FluentModbus.ModbusExceptionCode.OK, server.HandleRequest(1, FmFunctionCode.ReadHoldingRegisters, 0, 5));

        Assert.Equal(1, notified.Unit);
        Assert.Equal(ModbusFunctionCode.ReadHoldingRegisters, notified.Area);
        Assert.Equal(0, notified.Start);
        Assert.Equal(5, notified.Count);
        var range = Assert.Single(server.GetSegments(1, ModbusFunctionCode.ReadHoldingRegisters));
        Assert.Equal(0, range.Start);
        Assert.Equal(4, range.End);
    }

    [Fact]
    public void HandleRequest_已覆盖范围不重复登记()
    {
        var server = new SimulatedPlcServer();
        var fired = 0;
        server.SegmentAutoAdded += (_, _, _, _) => fired++;
        server.EnsureUnit(1);
        server.HandleRequest(1, FmFunctionCode.ReadHoldingRegisters, 0, 5);

        server.HandleRequest(1, FmFunctionCode.ReadHoldingRegisters, 0, 5);
        server.HandleRequest(1, FmFunctionCode.ReadHoldingRegisters, 2, 3);

        Assert.Equal(1, fired);
        var range = Assert.Single(server.GetSegments(1, ModbusFunctionCode.ReadHoldingRegisters));
        Assert.Equal((ushort)0, range.Start);
        Assert.Equal((ushort)4, range.End);
    }

    [Fact]
    public void HandleRequest_相邻范围合并为一段()
    {
        var server = new SimulatedPlcServer();
        server.EnsureUnit(1);
        server.HandleRequest(1, FmFunctionCode.ReadHoldingRegisters, 0, 5);
        server.HandleRequest(1, FmFunctionCode.ReadHoldingRegisters, 5, 5);

        var range = Assert.Single(server.GetSegments(1, ModbusFunctionCode.ReadHoldingRegisters));
        Assert.Equal((ushort)0, range.Start);
        Assert.Equal((ushort)9, range.End);
    }

    [Fact]
    public void HandleRequest_写功能码映射到对应读区()
    {
        var server = new SimulatedPlcServer();
        var areas = new List<ModbusFunctionCode>();
        server.SegmentAutoAdded += (_, area, _, _) => areas.Add(area);
        server.EnsureUnit(1);

        server.HandleRequest(1, FmFunctionCode.WriteSingleRegister, 100, 2);
        server.HandleRequest(1, FmFunctionCode.WriteSingleCoil, 0, 1);

        Assert.Equal(
            [ModbusFunctionCode.ReadHoldingRegisters, ModbusFunctionCode.ReadCoils],
            areas);
        Assert.Single(server.GetSegments(1, ModbusFunctionCode.ReadCoils));
        Assert.Empty(server.GetSegments(1, ModbusFunctionCode.ReadDiscreteInputs));
    }

    [Fact]
    public void HandleRequest_数量为0或从站未登记时不触发()
    {
        var server = new SimulatedPlcServer();
        var fired = 0;
        server.SegmentAutoAdded += (_, _, _, _) => fired++;
        server.EnsureUnit(1);

        server.HandleRequest(1, FmFunctionCode.ReadHoldingRegisters, 0, 0);
        server.HandleRequest(9, FmFunctionCode.ReadHoldingRegisters, 0, 5);

        Assert.Equal(0, fired);
        Assert.Empty(server.GetSegments(9, ModbusFunctionCode.ReadHoldingRegisters));
    }

    [Fact]
    public void HandleRequest_地址越界时钳制到上限()
    {
        var server = new SimulatedPlcServer();
        ushort notifiedCount = 0;
        server.SegmentAutoAdded += (_, _, start, count) =>
        {
            Assert.Equal((ushort)65530, start);
            notifiedCount = count;
        };
        server.EnsureUnit(1);

        server.HandleRequest(1, FmFunctionCode.ReadHoldingRegisters, 65530, 100);

        Assert.Equal(6, notifiedCount);
        var range = Assert.Single(server.GetSegments(1, ModbusFunctionCode.ReadHoldingRegisters));
        Assert.Equal((ushort)65535, range.End);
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

    #endregion

    #region 启停与数据读写

    [Fact]
    public void StartStop_运行状态与缓冲读写正确()
    {
        using var server = new SimulatedPlcServer();
        var port = GetFreePort();
        server.EnsureUnit(1);

        server.Start(port);
        Assert.True(server.IsRunning);
        Assert.Equal("127.0.0.1:" + port, server.EndpointDisplay);

        server.WriteRegister(1, 10, 42);
        server.WriteCoil(1, 3, true);
        Assert.Equal((ushort)42, server.ReadRegister(1, 10));
        Assert.True(server.ReadCoil(1, 3));

        server.Stop();
        Assert.False(server.IsRunning);
    }

    [Fact]
    public async Task 主站写入_触发数据变化并写入缓冲()
    {
        using var server = new SimulatedPlcServer();
        var port = GetFreePort();
        server.EnsureUnit(1);
        server.Start(port);

        var changed = new TaskCompletionSource<(ModbusFunctionCode Area, IReadOnlyList<int> Addresses)>();
        server.DataChanged += (_, area, addresses) => changed.TrySetResult((area, addresses));

        using var client = new FluentModbus.ModbusTcpClient();
        client.Connect(new IPEndPoint(IPAddress.Loopback, port));
        client.WriteSingleRegister(1, 100, (ushort)42);

        var completed = await Task.WhenAny(changed.Task, Task.Delay(TimeSpan.FromSeconds(10)));
        Assert.True(completed == changed.Task, "未收到主站写入事件");
        var change = await changed.Task;
        Assert.Equal(ModbusFunctionCode.ReadHoldingRegisters, change.Area);
        Assert.Contains(100, change.Addresses);
        Assert.Equal((ushort)42, server.ReadRegister(1, 100));
    }

    [Fact]
    public async Task 主站读取_自动登记未覆盖地址()
    {
        using var server = new SimulatedPlcServer();
        var port = GetFreePort();
        server.EnsureUnit(1);
        server.Start(port);

        var added = new TaskCompletionSource<(ushort Start, ushort Count)>();
        server.SegmentAutoAdded += (_, _, start, count) => added.TrySetResult((start, count));

        using var client = new FluentModbus.ModbusTcpClient();
        client.Connect(new IPEndPoint(IPAddress.Loopback, port));
        _ = client.ReadHoldingRegisters<ushort>(1, 200, 5);

        var completed = await Task.WhenAny(added.Task, Task.Delay(TimeSpan.FromSeconds(10)));
        Assert.True(completed == added.Task, "未收到自动登记事件");
        var addition = await added.Task;
        Assert.Equal(200, addition.Start);
        Assert.Equal(5, addition.Count);
    }

    #endregion

    private static int GetFreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }
}
