using DevicePoller.Core.Configuration;
using DevicePoller.Core.Tests.TestDoubles;
using DevicePoller.ViewModels.Plc;
using Xunit;

namespace DevicePoller.Core.Tests.ViewModels.Plc;

/// <summary>连接删除：确认后移除，确认文案按监控点位数提示级联范围</summary>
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

    private static PlcClientViewModel CreateViewModel(NullDialogService dialog, params string[] names)
        => new(
            new StubProtocolClientFactory(),
            dialog,
            new PollerProject
            {
                Connections = names.Select(name => new ConnectionConfig { Name = name }).ToList(),
            });
}
