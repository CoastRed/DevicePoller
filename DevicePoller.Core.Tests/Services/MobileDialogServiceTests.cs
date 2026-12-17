using DevicePoller.Services;
using DevicePoller.ViewModels.Dialogs;
using Xunit;

namespace DevicePoller.Core.Tests.Services;

/// <summary>移动端对话框服务在宿主未挂载时（无主视图 / 单元测试）必须按取消处理且不构造任何视图</summary>
public sealed class MobileDialogServiceTests
{
    [Fact]
    public async Task 宿主未挂载时_表单与确认框按取消处理_文件选择返回空()
    {
        var service = new MobileDialogService(new DialogHost());

        Assert.False(await service.ShowConfirmAsync("删除连接", "确认删除？"));
        Assert.Null(await service.ShowConnectionDialogAsync(new ConnectionDialogViewModel("连接 1", [])));
        Assert.Null(await service.ShowSocketSessionDialogAsync(new SocketSessionDialogViewModel()));
        Assert.Null(await service.ShowSerialSessionDialogAsync(new SerialSessionDialogViewModel()));
        Assert.Null(await service.PickOpenFilePathAsync("选择文件"));
        Assert.Null(await service.PickSaveFilePathAsync("log.txt"));
        Assert.Null(await service.PickSaveFilePathAsync("log.txt", "txt", "文本", ["*.txt"]));
    }

    [Fact]
    public void 宿主未挂载时_未显示任何对话框()
    {
        var host = new DialogHost();

        Assert.False(host.IsAttached);
        Assert.False(host.IsOpen);
        Assert.Null(host.TopLevel);
    }
}
