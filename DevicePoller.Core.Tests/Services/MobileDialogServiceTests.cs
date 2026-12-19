using DevicePoller.Core.Tests.TestDoubles;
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
        Assert.Null(await service.OpenSaveFileAsync("log.txt", "txt", "文本", ["*.txt"]));
        Assert.Null(await service.OpenReadFileAsync("选择文件"));
    }

    [Fact]
    public async Task 接口默认实现_桥接路径版选择器_按路径创建可写流与可读流()
    {
        var directory = Path.Combine(Path.GetTempPath(), "dp_dialog_stream_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var savePath = Path.Combine(directory, "export.txt");
        var readPath = Path.Combine(directory, "input.txt");
        try
        {
            await File.WriteAllTextAsync(readPath, "已有内容");
            IDialogService service = new NullDialogService { SaveFilePath = savePath, OpenFilePath = readPath };

            await using (var saveStream = await service.OpenSaveFileAsync("export", "txt", "文本", ["*.txt"]))
            {
                Assert.NotNull(saveStream);
                Assert.True(saveStream.CanWrite);
                await saveStream.WriteAsync("导出内容"u8.ToArray());
            }

            var picked = await service.OpenReadFileAsync("选择文件");
            Assert.NotNull(picked);
            Assert.Equal("input.txt", picked.Value.Name);
            await using var readStream = picked.Value.Stream;
            using var reader = new StreamReader(readStream);
            Assert.Equal("已有内容", await reader.ReadToEndAsync());
            Assert.Equal("导出内容", await File.ReadAllTextAsync(savePath));

            IDialogService cancelled = new NullDialogService();
            Assert.Null(await cancelled.OpenSaveFileAsync("export", "txt", "文本", ["*.txt"]));
            Assert.Null(await cancelled.OpenReadFileAsync("选择文件"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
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
