using DevicePoller.Core.Configuration;
using DevicePoller.Core.Serial;
using DevicePoller.Core.Tests.TestDoubles;
using DevicePoller.Services;
using DevicePoller.ViewModels.Dialogs;
using DevicePoller.ViewModels.Serial;
using Xunit;

namespace DevicePoller.Core.Tests.ViewModels.Serial;

public sealed class SerialDebugViewModelTests
{
    private sealed class RecordingToastService : IToastService
    {
        public List<string> Errors { get; } = [];
        public void ShowSuccess(string message) { }
        
        public void ShowError(string message) => Errors.Add(message);
    }

    [Fact]
    public async Task AddSession与Remove_活动态禁止删除并弹提示_关闭后确认删除成功()
    {
        var factory = new StubSerialSessionFactory();
        var enumerator = new StubSerialPortEnumerator(new SerialPortInfo("COM3", "COM3 (CH340)"));
        var toast = new RecordingToastService();
        var dialog = new NullDialogService(confirm: true)
        {
            SerialSessionResult = new SerialSessionDialogResult(
                "温控表",
                string.Empty,
                new SerialSessionSettings { PortName = "COM3", BaudRate = 9600 },
                []),
        };
        var projectChangedCount = 0;
        var vm = new SerialDebugViewModel(factory, enumerator, new PollerProject(), dialog, toast, dispatchToUi: static a => a());
        vm.ProjectChanged += (_, _) => projectChangedCount++;

        await vm.AddSessionCommand.ExecuteAsync(null);
        Assert.Single(vm.Sessions);
        Assert.NotNull(vm.SelectedSession);
        Assert.Equal("温控表", vm.SelectedSession.Name);
        Assert.Equal(1, projectChangedCount);

        // 串口打开状态下尝试删除：禁止删除并给出警告提示
        await vm.SelectedSession.OpenSessionAsync();
        Assert.True(vm.SelectedSession.IsActive);
        await vm.RemoveSessionCommand.ExecuteAsync(vm.SelectedSession);
        Assert.Single(vm.Sessions);
        Assert.Single(toast.Errors);

        // 关闭全部后允许删除
        await vm.CloseAllSessionsAsync();
        await vm.RemoveSessionCommand.ExecuteAsync(vm.Sessions[0]);
        Assert.Empty(vm.Sessions);
        Assert.Empty(vm.ExportSerialSessions());
    }
}