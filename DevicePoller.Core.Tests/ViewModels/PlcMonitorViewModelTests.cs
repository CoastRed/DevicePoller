using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using DevicePoller.Services;
using DevicePoller.ViewModels;
using DevicePoller.Core.Tests.TestDoubles;
using Xunit;

namespace DevicePoller.Core.Tests.ViewModels;

public sealed class PlcMonitorViewModelTests
{
    [Fact]
    public void 点位名称搜索_只保留匹配点位()
    {
        var viewModel = CreateViewModel("Temperature", "Pressure");

        viewModel.PointSearchText = "temp";

        var group = Assert.Single(viewModel.FilteredGroups);
        var row = Assert.Single(group.VisiblePoints);
        Assert.Equal("Temperature", row.Name);
    }

    [Fact]
    public void 清除点位搜索_恢复全部点位显示()
    {
        var viewModel = CreateViewModel("Temperature", "Pressure");
        viewModel.PointSearchText = "temp";

        viewModel.ClearPointSearchCommand.Execute(null);

        Assert.Equal(string.Empty, viewModel.PointSearchText);
        Assert.False(viewModel.HasPointSearchText);
        Assert.Equal(2, Assert.Single(viewModel.FilteredGroups).VisiblePoints.Count);
    }

    [Fact]
    public void 点位名称为空时表格保持空显示()
    {
        var viewModel = CreateViewModel(string.Empty, "Temperature");

        var rows = Assert.Single(viewModel.FilteredGroups).Points;
        Assert.Equal(string.Empty, rows[0].NameDisplay);
        Assert.Equal("Temperature", rows[1].NameDisplay);
    }

    [Fact]
    public void 点位初始值保持空显示()
    {
        var row = new MonitorPointRow("PLC-A", 1, "Temperature", ModbusFunctionCode.ReadHoldingRegisters, 0, RegisterDataType.Int16);

        Assert.Equal(string.Empty, row.Value);
    }

    [Fact]
    public void 点位读取成功后清除失败状态()
    {
        var row = new MonitorPointRow("PLC-A", 1, "Temperature", ModbusFunctionCode.ReadHoldingRegisters, 0, RegisterDataType.Int16);
        row.MarkReadFailed();

        row.Update("123");

        Assert.Equal("123", row.Value);
        Assert.False(row.IsValueFailed);
    }

    [Fact]
    public void 点位读取失败后显示红色失败文本()
    {
        var row = new MonitorPointRow("PLC-A", 1, "Temperature", ModbusFunctionCode.ReadHoldingRegisters, 0, RegisterDataType.Int16);
        row.Update("123");

        row.MarkReadFailed();

        Assert.Equal(DevicePoller.Localization.Strings.Get("Mon_ReadFailed"), row.Value);
        Assert.True(row.IsValueFailed);
    }

    [Fact]
    public async Task 写入结果_显示在分组级状态中()
    {
        var group = new MonitorGroupViewModel(new TestProtocolClientFactory(), "PLC-A", () => { });
        group.TryAddPoint(1, "Temperature", ModbusFunctionCode.ReadHoldingRegisters, 0, RegisterDataType.Int16);
        var row = Assert.Single(group.Points);

        await group.WritePointCommand.ExecuteAsync(row);

        Assert.StartsWith("Temperature", group.LastWriteStatusText, StringComparison.Ordinal);
        Assert.Contains(DevicePoller.Localization.Strings.Get("Mon_WriteNotConnected"), group.LastWriteStatusText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task 写入成功结果_包含点位名称和写入值()
    {
        var factory = new SingleStubProtocolClientFactory();
        var group = new MonitorGroupViewModel(factory, "PLC-A", () => { });
        group.TryAddPoint(1, "Temperature", ModbusFunctionCode.ReadCoils, 0, RegisterDataType.Bool);
        var row = Assert.Single(group.Points);
        await group.StartAsync(new ModbusConnectionSettings { Transport = ModbusTransport.Tcp }, 50);

        try
        {
            await group.WriteCoilTrueCommand.ExecuteAsync(row);
        }
        finally
        {
            await group.StopAsync();
        }

        var expected = DevicePoller.Localization.Strings.Format(
            "Status_WritePointResult",
            "Temperature",
            DevicePoller.Localization.Strings.Format("Status_WriteValueSuccess", "True"));
        Assert.Equal(expected, group.LastWriteStatusText);
    }

    [Fact]
    public async Task 写入成功结果_点位名称为空时回退使用地址()
    {
        var factory = new SingleStubProtocolClientFactory();
        var group = new MonitorGroupViewModel(factory, "PLC-A", () => { });
        group.TryAddPoint(1, string.Empty, ModbusFunctionCode.ReadCoils, 12, RegisterDataType.Bool);
        var row = Assert.Single(group.Points);
        await group.StartAsync(new ModbusConnectionSettings { Transport = ModbusTransport.Tcp }, 50);

        try
        {
            await group.WriteCoilTrueCommand.ExecuteAsync(row);
        }
        finally
        {
            await group.StopAsync();
        }

        var expected = DevicePoller.Localization.Strings.Format(
            "Status_WritePointResult",
            "12",
            DevicePoller.Localization.Strings.Format("Status_WriteValueSuccess", "True"));
        Assert.Equal(expected, group.LastWriteStatusText);
    }

    [Fact]
    public void 标签文本_默认只显示用户标签()
    {
        var named = new MonitorPointRow("PLC-A", 1, "Temperature", ModbusFunctionCode.ReadCoils, 0, RegisterDataType.Bool, ["现场", "告警"]);
        var empty = new MonitorPointRow("PLC-A", 1, string.Empty, ModbusFunctionCode.ReadCoils, 0, RegisterDataType.Bool);

        Assert.Equal("现场,告警", named.TagsText);
        Assert.Equal(string.Empty, empty.TagsText);
    }

    [Fact]
    public async Task 临时写入_未启动监控时自动连接写入并关闭()
    {
        var factory = new SingleStubProtocolClientFactory();
        var group = new MonitorGroupViewModel(factory, "PLC-A", () => { }, () => new ModbusConnectionSettings { Transport = ModbusTransport.Tcp });
        group.TryAddPoint(1, "Temperature", ModbusFunctionCode.ReadCoils, 8, RegisterDataType.Bool);
        var row = Assert.Single(group.Points);

        await group.WriteCoilTrueCommand.ExecuteAsync(row);

        var expected = DevicePoller.Localization.Strings.Format(
            "Status_WritePointResult", "Temperature",
            DevicePoller.Localization.Strings.Format("Status_WriteValueSuccess", "True"));
        Assert.Equal(expected, group.LastWriteStatusText);
        Assert.Equal(1, factory.Client.ConnectCount);
        Assert.Equal(1, factory.Client.DisconnectCount);
        Assert.Equal(1, factory.Client.DisposeCount);
        Assert.False(factory.Client.IsConnected);
    }

    [Theory]
    [InlineData("WriteRegisterOneCommand", 1)]
    [InlineData("WriteRegisterZeroCommand", 0)]
    public async Task 寄存器快捷写入_未启动监控时临时连接写入指定值(string commandName, ushort expectedValue)
    {
        var factory = new SingleStubProtocolClientFactory();
        var group = new MonitorGroupViewModel(factory, "PLC-A", () => { }, () => new ModbusConnectionSettings { Transport = ModbusTransport.Tcp });
        group.TryAddPoint(1, "Register", ModbusFunctionCode.ReadHoldingRegisters, 20, RegisterDataType.Int16);
        var row = Assert.Single(group.Points);
        var command = Assert.IsAssignableFrom<IAsyncRelayCommand<MonitorPointRow?>>(typeof(MonitorGroupViewModel).GetProperty(commandName)!.GetValue(group));

        await command.ExecuteAsync(row);

        Assert.Equal(20, factory.Client.LastSingleWrite.Start);
        Assert.Equal(expectedValue, factory.Client.LastSingleWrite.Value);
        Assert.Equal(1, factory.Client.ConnectCount);
        Assert.Equal(1, factory.Client.DisposeCount);
        Assert.False(factory.Client.IsConnected);
    }

    [Fact]
    public async Task 读取一次_未启动监控时临时连接读取并更新值()
    {
        var factory = new SingleStubProtocolClientFactory();
        var group = new MonitorGroupViewModel(factory, "PLC-A", () => { }, () => new ModbusConnectionSettings { Transport = ModbusTransport.Tcp });
        group.TryAddPoint(1, "Temperature", ModbusFunctionCode.ReadHoldingRegisters, 10, RegisterDataType.Int16);
        var row = Assert.Single(group.Points);
        Assert.Equal(group.ReadPointOnceCommand, row.ReadOnceCommand);
        factory.Client.HoldingRegisterResults.Enqueue([123]);

        await group.ReadPointOnceCommand.ExecuteAsync(row);

        Assert.Equal("123", row.Value);
        Assert.False(row.IsValueFailed);
        Assert.Equal(1, factory.Client.ConnectCount);
        Assert.Equal(1, factory.Client.DisconnectCount);
        Assert.Equal(1, factory.Client.DisposeCount);
        Assert.False(factory.Client.IsConnected);
    }

    [Fact]
    public async Task 读取一次_开始监控后命令不可执行()
    {
        var factory = new SingleStubProtocolClientFactory();
        var group = new MonitorGroupViewModel(factory, "PLC-A", () => { }, () => new ModbusConnectionSettings { Transport = ModbusTransport.Tcp });
        group.TryAddPoint(1, "Temperature", ModbusFunctionCode.ReadHoldingRegisters, 10, RegisterDataType.Int16);
        var row = Assert.Single(group.Points);
        await group.StartAsync(new ModbusConnectionSettings { Transport = ModbusTransport.Tcp }, 50);

        try
        {
            Assert.False(group.ReadPointOnceCommand.CanExecute(row));
            Assert.Equal(0, factory.Client.TotalOperations);
        }
        finally
        {
            await group.StopAsync();
        }
    }

    private static PlcMonitorViewModel CreateViewModel(params string[] pointNames)
    {
        var project = new PollerProject
        {
            MonitorGroups =
            [
                new MonitorGroupConfig
                {
                    ConnectionName = "PLC-A",
                    Points = pointNames.Select(name => new MonitorPointConfig { Name = name }).ToList(),
                },
            ],
        };
        var factory = new TestProtocolClientFactory();
        var dialogService = new TestDialogService();
        return new PlcMonitorViewModel(
            factory,
            new PlcClientViewModel(factory, dialogService, project),
            project);
    }

    private sealed class TestProtocolClientFactory : IProtocolClientFactory
    {
        public IProtocolClient Create(ModbusConnectionSettings settings)
            => new StubProtocolClient();
    }

    private sealed class SingleStubProtocolClientFactory : IProtocolClientFactory
    {
        public StubProtocolClient Client { get; } = new();

        public IProtocolClient Create(ModbusConnectionSettings settings)
            => Client;
    }

    private sealed class TestDialogService : IDialogService
    {
        public Task<ConnectionDialogResult?> ShowConnectionDialogAsync(ConnectionDialogViewModel viewModel)
            => Task.FromResult<ConnectionDialogResult?>(null);

        public Task<bool> ShowConfirmAsync(string title, string message)
            => Task.FromResult(false);

        public Task<SimulatedServerConfig?> ShowSimulatorPlcDialogAsync(SimulatorPlcDialogViewModel viewModel)
            => Task.FromResult<SimulatedServerConfig?>(null);
    }
}
