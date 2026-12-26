using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using DevicePoller.Core.Tests.TestDoubles;
using DevicePoller.ViewModels.Dialogs;
using DevicePoller.ViewModels.Plc;
using Xunit;

namespace DevicePoller.Core.Tests.ViewModels.Plc;

/// <summary>连接删除确认与级联文案；轮询配置变更的保存与导出</summary>
public sealed class PlcClientViewModelTests
{
    [Fact]
    public async Task 删除连接_未确认时保留()
    {
        var dialog = new NullDialogService(confirm: false);
        var viewModel = CreateViewModel(dialog, "PLC-A");

        await viewModel.RemoveConnectionCommand.ExecuteAsync(Assert.Single(viewModel.Connections));

        Assert.Single(viewModel.Connections);
        Assert.Equal("PLC-A", viewModel.Connections[0].Name);
        Assert.False(string.IsNullOrEmpty(dialog.LastConfirmTitle));
    }

    [Fact]
    public async Task 删除连接_确认后移除并刷新选中连接()
    {
        var viewModel = CreateViewModel(new NullDialogService(confirm: true), "PLC-A", "PLC-B");
        viewModel.SelectedConnection = viewModel.Connections[0];

        await viewModel.RemoveConnectionCommand.ExecuteAsync(viewModel.Connections[0]);

        var remaining = Assert.Single(viewModel.Connections);
        Assert.Equal("PLC-B", remaining.Name);
        Assert.Same(remaining, viewModel.SelectedConnection);
    }

    [Fact]
    public async Task 删除连接_无监控点位时确认文案不带数量_有监控点位时带数量()
    {
        var dialog = new NullDialogService(confirm: true);
        var viewModel = CreateViewModel(dialog, "PLC-A", "PLC-B");

        viewModel.DependentPointCountProvider = _ => 0;
        await viewModel.RemoveConnectionCommand.ExecuteAsync(viewModel.Connections[0]);
        Assert.DoesNotContain("监控点位", dialog.LastConfirmMessage);
        Assert.Equal("PLC-B", Assert.Single(viewModel.Connections).Name);

        viewModel.DependentPointCountProvider = _ => 3;
        await viewModel.RemoveConnectionCommand.ExecuteAsync(viewModel.Connections[0]);
        Assert.Contains("3", dialog.LastConfirmMessage);
        Assert.Empty(viewModel.Connections);
    }

    [Fact]
    public void 轮询点位与周期变更_触发工程保存()
    {
        var viewModel = CreateViewModel(new NullDialogService(), "PLC-A");
        var saves = 0;
        viewModel.ProjectChanged += (_, _) => saves++;
        var connection = viewModel.Connections[0];

        connection.AddPollPointCommand.Execute(null);
        Assert.Equal(1, saves);

        connection.PollingIntervalMs = "1000";
        Assert.Equal(2, saves);

        connection.RemovePollPointCommand.Execute(null);
        Assert.Equal(3, saves);

        connection.AddPollPointCommand.Execute(null);
        connection.RemoveAllPollPointsCommand.Execute(null);
        Assert.Equal(5, saves);
    }

    [Fact]
    public async Task 新建连接后增加轮询点位_触发工程保存()
    {
        var dialog = new NullDialogService
        {
            ConnectionResult = new ConnectionDialogResult("PLC-B", string.Empty, new ModbusConnectionSettings()),
        };
        var viewModel = CreateViewModel(dialog, "PLC-A");
        await viewModel.AddConnectionCommand.ExecuteAsync(null);
        var saves = 0;
        viewModel.ProjectChanged += (_, _) => saves++;

        viewModel.Connections[1].AddPollPointCommand.Execute(null);

        Assert.Equal(1, saves);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("0")]
    public void 轮询周期无效_导出保留点位并沿用上次有效周期(string invalid)
    {
        var viewModel = CreateViewModel(new NullDialogService(), "PLC-A");
        var connection = viewModel.Connections[0];
        connection.AddPollPointCommand.Execute(null);
        connection.PollingIntervalMs = "800";

        connection.PollingIntervalMs = invalid;

        var polling = Assert.Single(viewModel.ExportConnections()).Polling;
        Assert.NotNull(polling);
        Assert.Single(polling.Points);
        Assert.Equal(800, polling.IntervalMs);
        Assert.NotNull(connection.PollingIntervalError);
    }

    private static PlcClientViewModel CreateViewModel(NullDialogService dialog, params string[] names)
        => new(
            new StubProtocolClientFactory(),
            dialog,
            new PollerProject
            {
                Connections = names.Select(name => new ConnectionConfig { Name = name }).ToList(),
            });
}
