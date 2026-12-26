using System.Diagnostics;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using DevicePoller.Core.Tests.TestDoubles;
using DevicePoller.ViewModels.Plc;
using Xunit;

namespace DevicePoller.Core.Tests.ViewModels.Plc;

/// <summary>请求在途时停止轮询：调用线程立即返回，收尾在后台完成且不再发新请求</summary>
public sealed class PollingStopResponsivenessTests
{
    private const int SlowReadMilliseconds = 1500;

    [Fact]
    public async Task 监控分组停止_调用立即返回且不再发新请求()
    {
        var factory = new SingleStubProtocolClientFactory();
        var stub = factory.Client;
        stub.OperationDelayMilliseconds = SlowReadMilliseconds;
        var group = new MonitorGroupViewModel(factory, "PLC-A", () => { });
        group.TryAddPoint(1, "a", ModbusFunctionCode.ReadHoldingRegisters, 0, RegisterDataType.Int16);
        group.TryAddPoint(1, "b", ModbusFunctionCode.ReadHoldingRegisters, 1, RegisterDataType.Int16);
        group.SetPointNameFilter(string.Empty);
        Assert.True(await group.StartAsync(new ModbusConnectionSettings(), 50));
        await WaitForRequestAsync(stub);

        var stopwatch = Stopwatch.StartNew();
        var shutdown = group.StopAsync();

        Assert.True(stopwatch.ElapsedMilliseconds < 200, $"停止阻塞了 {stopwatch.ElapsedMilliseconds} ms");
        Assert.False(group.IsRunning);
        await shutdown;
        Assert.Equal(1, stub.TotalOperations);
        Assert.Equal(1, stub.DisposeCount);
    }

    [Fact]
    public async Task 连接页停止轮询与断开_调用立即返回()
    {
        var factory = new SingleStubProtocolClientFactory();
        var stub = factory.Client;
        stub.OperationDelayMilliseconds = SlowReadMilliseconds;
        var connection = new ConnectionViewModel(factory, "PLC-A", new ModbusConnectionSettings(), string.Empty);
        await connection.ConnectAsync();
        connection.AddPollPointCommand.Execute(null);
        connection.PollingIntervalMs = "50";
        connection.StartPollingCommand.Execute(null);
        await WaitForRequestAsync(stub);

        var stopwatch = Stopwatch.StartNew();
        connection.StopPollingCommand.Execute(null);
        var disconnect = connection.DisconnectAsync();

        Assert.True(stopwatch.ElapsedMilliseconds < 200, $"停止阻塞了 {stopwatch.ElapsedMilliseconds} ms");
        Assert.False(connection.IsPolling);
        await disconnect;
        Assert.Equal(1, stub.TotalOperations);
        Assert.False(connection.IsConnected);
    }

    private static async Task WaitForRequestAsync(StubProtocolClient stub)
    {
        var deadline = Stopwatch.StartNew();
        while (stub.TotalOperations == 0)
        {
            Assert.True(deadline.ElapsedMilliseconds < 5000, "轮询未发出请求");
            await Task.Delay(10);
        }
    }
}
