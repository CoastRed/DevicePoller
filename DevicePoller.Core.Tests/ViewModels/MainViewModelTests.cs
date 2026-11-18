using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using DevicePoller.Core.Tests.TestDoubles;
using DevicePoller.Services;
using DevicePoller.ViewModels;
using Serilog.Core;
using Xunit;

namespace DevicePoller.Core.Tests.ViewModels;

public sealed class MainViewModelTests
{
    [Fact]
    public void 打开配置命令_切换到配置页并收起抽屉()
    {
        var main = CreateMain();

        main.OpenConfigCommand.Execute(null);

        Assert.Same(main.Config, main.SelectedNavItem?.Page);
        Assert.False(main.IsPaneOpen);
    }

    private static MainViewModel CreateMain()
    {
        var project = new PollerProject();
        var factory = new StubProtocolClientFactory();
        var client = new PlcClientViewModel(factory, new NullDialogService(), project);
        var simulator = new PlcSimulatorViewModel(new NullDialogService(), project);
        var monitor = new PlcMonitorViewModel(factory, client, project);
        var config = new ConfigViewModel(new LoggingController(new LoggingLevelSwitch()), project);

        return new MainViewModel(client, simulator, monitor, config, project);
    }

    private sealed class StubProtocolClientFactory : IProtocolClientFactory
    {
        public IProtocolClient Create(ModbusConnectionSettings settings)
            => new StubProtocolClient();
    }

    private sealed class NullDialogService : IDialogService
    {
        public Task<ConnectionDialogResult?> ShowConnectionDialogAsync(ConnectionDialogViewModel viewModel)
            => Task.FromResult<ConnectionDialogResult?>(null);

        public Task<bool> ShowConfirmAsync(string title, string message)
            => Task.FromResult(false);

        public Task<SimulatedServerConfig?> ShowSimulatorPlcDialogAsync(SimulatorPlcDialogViewModel viewModel)
            => Task.FromResult<SimulatedServerConfig?>(null);
    }
}