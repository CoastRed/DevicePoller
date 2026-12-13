using DevicePoller.Core.Configuration;
using DevicePoller.Core.Serial;
using DevicePoller.Core.Tests.TestDoubles;
using DevicePoller.ViewModels.Dialogs;
using DevicePoller.ViewModels.Serial;
using Xunit;

namespace DevicePoller.Core.Tests.ViewModels.Serial;

public sealed class SerialDebugViewModelTests
{
    [Fact]
    public async Task AddSession与Duplicate与Remove_遵循活动态禁止删除与二次确认()
    {
        var factory = new StubSerialSessionFactory();
        var enumerator = new StubSerialPortEnumerator(new SerialPortInfo("COM3", "COM3 (CH340)"));
        var dialog = new NullDialogService(confirm: true)
        {
            SerialSessionResult = new SerialSessionDialogResult(
                "温控表",
                "车间A",
                new SerialSessionSettings { PortName = "COM3", BaudRate = 9600 },
                []),
        };
        var projectChangedCount = 0;
        var vm = new SerialDebugViewModel(factory, enumerator, new PollerProject(), dialog, dispatchToUi: static a => a());
        vm.ProjectChanged += (_, _) => projectChangedCount++;

        await vm.AddSessionCommand.ExecuteAsync(null);
        Assert.Single(vm.Sessions);
        Assert.NotNull(vm.SelectedSession);
        Assert.Equal("温控表", vm.SelectedSession.Name);
        Assert.Equal(1, projectChangedCount);

        // 打开后禁止删除
        await vm.SelectedSession.OpenSessionAsync();
        Assert.True(vm.SelectedSession.IsActive);
        await vm.RemoveSessionCommand.ExecuteAsync(vm.SelectedSession);
        Assert.Single(vm.Sessions);

        // 复制为新会话
        dialog.SerialSessionResult = new SerialSessionDialogResult(
            "温控表2",
            "车间A",
            new SerialSessionSettings { PortName = "COM4", BaudRate = 9600 },
            []);
        await vm.DuplicateSessionCommand.ExecuteAsync(vm.SelectedSession);
        Assert.Equal(2, vm.Sessions.Count);

        // 关闭全部后允许删除
        await vm.CloseAllSessionsAsync();
        await vm.RemoveSessionCommand.ExecuteAsync(vm.Sessions[0]);
        Assert.Single(vm.Sessions);
        Assert.Single(vm.ExportSerialSessions());
    }
}