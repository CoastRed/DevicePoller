using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using DevicePoller.Core.Tests.TestDoubles;
using DevicePoller.ViewModels.Dialogs;
using DevicePoller.ViewModels.Plc;
using Xunit;

namespace DevicePoller.Core.Tests.ViewModels.Plc;

/// <summary>只读连接：任何入口都不产生写请求</summary>
public sealed class ReadOnlyConnectionTests
{
    private static (PlcClientViewModel Client, PlcMonitorViewModel Monitor, SingleStubProtocolClientFactory Factory) Create(bool readOnly)
    {
        var factory = new SingleStubProtocolClientFactory();
        var project = new PollerProject
        {
            Connections =
            [
                new ConnectionConfig { Name = "PLC-A", IsReadOnly = readOnly },
                new ConnectionConfig { Name = "PLC-B" },
            ],
            MonitorGroups =
            [
                Group("PLC-A"),
                Group("PLC-B"),
            ],
        };
        var dialog = new NullDialogService(confirm: true);
        var client = new PlcClientViewModel(factory, dialog, project);
        var monitor = new PlcMonitorViewModel(factory, client, project, dialog);
        return (client, monitor, factory);
    }

    private static MonitorGroupConfig Group(string name) => new()
    {
        ConnectionName = name,
        Points =
        [
            new MonitorPointConfig { FunctionCode = ModbusFunctionCode.ReadCoils, Address = 0, DataType = RegisterDataType.Bool },
            new MonitorPointConfig { FunctionCode = ModbusFunctionCode.ReadHoldingRegisters, Address = 1, DataType = RegisterDataType.Int16 },
        ],
    };

    [Fact]
    public async Task 连接页写入_只读连接被拒绝()
    {
        var (client, _, factory) = Create(readOnly: true);
        var connection = client.Connections[0];
        await connection.ConnectAsync();

        Assert.False(connection.WriteCommand.CanExecute(null));
        await connection.WriteCommand.ExecuteAsync(null);

        Assert.Equal(0, factory.Client.TotalOperations);
    }

    [Fact]
    public async Task 监控行内写入与快捷写_只读连接全部拒绝()
    {
        var (_, monitor, factory) = Create(readOnly: true);
        var group = monitor.Groups[0];
        var coil = group.Points.Single(p => p.IsCoilWritable);
        var register = group.Points.Single(p => p.IsRegisterWritable);

        Assert.True(group.IsReadOnly);
        Assert.False(group.WritePointCommand.CanExecute(register));
        await group.WriteCoilTrueCommand.ExecuteAsync(coil);
        await group.WriteCoilFalseCommand.ExecuteAsync(coil);
        await group.WritePointCommand.ExecuteAsync(register);
        await group.WriteRegisterOneCommand.ExecuteAsync(register);
        await group.WriteRegisterZeroCommand.ExecuteAsync(register);

        Assert.Equal(0, factory.Client.TotalOperations);
        Assert.False(monitor.Groups[1].IsReadOnly);
    }

    [Fact]
    public async Task 脚本含只读连接_整体不执行()
    {
        var (_, monitor, factory) = Create(readOnly: true);
        monitor.NewWriteScriptName = "开机";
        monitor.AddWriteScriptCommand.Execute(null);
        monitor.RefreshWritePointOptions();
        // 先放可写连接的步骤，确认不会出现执行一半的情况
        foreach (var owner in new[] { "PLC-B", "PLC-A" })
        {
            monitor.SelectedWritePoint = monitor.WritePointOptions.First(p => p.Group.ConnectionName == owner && p.Row.IsRegisterWritable);
            monitor.NewWriteStepValueText = "5";
            monitor.AddWriteStepCommand.Execute(null);
        }

        await monitor.SelectedWriteScript!.ExecuteCommand.ExecuteAsync(null);

        Assert.Equal(0, factory.Client.TotalOperations);
        Assert.Contains("PLC-A", monitor.WriteScriptStatusText);
    }

    [Fact]
    public async Task 编辑连接切换只读_监控分组同步且随工程导出()
    {
        var factory = new SingleStubProtocolClientFactory();
        var project = new PollerProject
        {
            Connections = [new ConnectionConfig { Name = "PLC-A" }],
            MonitorGroups = [Group("PLC-A")],
        };
        var dialog = new NullDialogService(confirm: true)
        {
            ConnectionResult = new ConnectionDialogResult("PLC-A", string.Empty, new ModbusConnectionSettings(), IsReadOnly: true),
        };
        var client = new PlcClientViewModel(factory, dialog, project);
        var monitor = new PlcMonitorViewModel(factory, client, project, dialog);

        await client.EditConnectionCommand.ExecuteAsync(client.Connections[0]);

        Assert.True(monitor.Groups[0].IsReadOnly);
        Assert.True(Assert.Single(client.ExportConnections()).IsReadOnly);
    }
}
