using System.Diagnostics;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using DevicePoller.Core.Polling;
using DevicePoller.Core.Tests.TestDoubles;
using DevicePoller.ViewModels.Dialogs;
using DevicePoller.ViewModels.Plc;
using Xunit;

namespace DevicePoller.Core.Tests.ViewModels.Plc;

/// <summary>连接页与监控页按连接的合并选项发请求</summary>
public sealed class MergedPollingTests
{
    [Fact]
    public async Task 连接页轮询100个连续寄存器_每轮只发一个请求()
    {
        var factory = new SingleStubProtocolClientFactory();
        var connection = new ConnectionViewModel(factory, "PLC-A", new ModbusConnectionSettings(), string.Empty);
        await connection.ConnectAsync();
        connection.NewPointCount = "100";
        connection.AddPollPointCommand.Execute(null);
        connection.PollingIntervalMs = "500";

        connection.StartPollingCommand.Execute(null);
        await WaitForRequestAsync(factory.Client);
        connection.StopPollingCommand.Execute(null);
        await connection.DisconnectAsync();

        Assert.Equal(1, factory.Client.TotalOperations);
        Assert.Equal((ushort)100, factory.Client.LastHoldingRead.Count);
    }

    [Theory]
    [InlineData(true, 1, 100)]
    [InlineData(false, 100, 1)]
    public async Task 监控分组按合并开关发请求(bool merge, int requests, int lastCount)
    {
        var factory = new SingleStubProtocolClientFactory();
        var group = new MonitorGroupViewModel(factory, "PLC-A", () => { });
        for (ushort address = 0; address < 100; address++)
        {
            group.TryAddPoint(1, string.Empty, ModbusFunctionCode.ReadHoldingRegisters, address, RegisterDataType.Int16);
        }

        Assert.True(await group.StartAsync(new ModbusConnectionSettings(), 1000, new PollReadOptions(merge)));
        var deadline = Stopwatch.StartNew();
        while (factory.Client.TotalOperations < requests)
        {
            Assert.True(deadline.ElapsedMilliseconds < 5000, "轮询未发出请求");
            await Task.Delay(10);
        }

        await group.StopAsync();

        Assert.Equal(requests, factory.Client.TotalOperations);
        Assert.Equal((ushort)lastCount, factory.Client.LastHoldingRead.Count);
    }

    [Fact]
    public async Task 编辑连接的合并选项_随工程导出()
    {
        var factory = new SingleStubProtocolClientFactory();
        var dialog = new NullDialogService(confirm: true)
        {
            ConnectionResult = new ConnectionDialogResult("PLC-A", string.Empty, new ModbusConnectionSettings(), MergeReads: false, MergeGap: 4),
        };
        var client = new PlcClientViewModel(factory, dialog, new PollerProject
        {
            Connections = [new ConnectionConfig { Name = "PLC-A" }],
        });

        await client.EditConnectionCommand.ExecuteAsync(client.Connections[0]);

        var exported = Assert.Single(client.ExportConnections());
        Assert.False(exported.MergeReads);
        Assert.Equal(4, exported.MergeGap);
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
