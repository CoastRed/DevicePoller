using DevicePoller.Core.Messaging;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Socket;
using DevicePoller.Core.Socket.TouchSocket;
using DevicePoller.Core.Tests.TestDoubles;
using DevicePoller.Services;
using Xunit;
using DevicePoller.ViewModels.Dialogs;
using DevicePoller.ViewModels.Socket;

namespace DevicePoller.Core.Tests.ViewModels.Socket;

public sealed class SocketDebugViewModelTests
{
    [Fact]
    public async Task 新建会话_确认后按对话框参数新增并选中()
    {
        var service = new StubSocketDialogService(new SocketSessionDialogResult(
            string.Empty,
            new SocketSessionSettings { Kind = SocketSessionKind.TcpServer, Host = "0.0.0.0", Port = 9000 }));
        var viewModel = CreateViewModel(service);

        await viewModel.AddSessionCommand.ExecuteAsync(null);

        var session = Assert.Single(viewModel.Sessions);
        Assert.Same(session, viewModel.SelectedSession);
        Assert.Equal("会话 1", session.Name);
        Assert.Equal(SocketSessionKind.TcpServer, session.Kind);
        Assert.Equal("0.0.0.0", session.Host);
        Assert.Equal(9000, session.Port);
        Assert.False(session.IsRunning);
    }

    [Fact]
    public async Task 新建会话_取消对话框时不新增()
    {
        var service = new StubSocketDialogService(null);
        var viewModel = CreateViewModel(service);

        await viewModel.AddSessionCommand.ExecuteAsync(null);

        Assert.Empty(viewModel.Sessions);
        Assert.Null(viewModel.SelectedSession);
    }

    [Fact]
    public async Task 新建会话_已填名称优先于默认名()
    {
        var service = new StubSocketDialogService(new SocketSessionDialogResult(
            "设备A",
            new SocketSessionSettings()));
        var viewModel = CreateViewModel(service);

        await viewModel.AddSessionCommand.ExecuteAsync(null);

        Assert.Equal("设备A", viewModel.Sessions[0].Name);
    }

    [Fact]
    public void 导出会话_往返保留锁定参数()
    {
        var viewModel = CreateViewModel(new StubSocketDialogService(null));
        viewModel.Sessions.Add(new SocketSessionViewModel(
            new TouchSocketSessionFactory(),
            new SocketSessionConfig
            {
                Name = "S1",
                Settings = new SocketSessionSettings
                {
                    Kind = SocketSessionKind.Udp,
                    LocalPort = 9001,
                    RemoteHost = "192.168.1.10",
                    RemotePort = 9002,
                    UseHex = true,
                },
            }));

        var exported = viewModel.ExportSocketSessions();

        var config = Assert.Single(exported);
        Assert.Equal("S1", config.Name);
        Assert.Equal(SocketSessionKind.Udp, config.Settings.Kind);
        Assert.Equal(9001, config.Settings.LocalPort);
        Assert.Equal("192.168.1.10", config.Settings.RemoteHost);
        Assert.Equal(9002, config.Settings.RemotePort);
        Assert.True(config.Settings.UseHex);
        Assert.Equal(TextEncodingKind.Utf8, config.Settings.TextEncoding);
    }

    [Fact]
    public async Task 删除会话_未确认时保留()
    {
        var viewModel = await CreateWithSessionAsync(new NullDialogService(confirm: false));

        await viewModel.RemoveSessionCommand.ExecuteAsync(Assert.Single(viewModel.Sessions));

        Assert.Single(viewModel.Sessions);
    }

    [Fact]
    public async Task 删除会话_确认后移除并刷新选中()
    {
        var viewModel = await CreateWithSessionAsync(new NullDialogService(confirm: true));

        await viewModel.RemoveSessionCommand.ExecuteAsync(Assert.Single(viewModel.Sessions));

        Assert.Empty(viewModel.Sessions);
        Assert.Null(viewModel.SelectedSession);
    }

    [Fact]
    public async Task 删除会话_运行中不弹确认也不删除()
    {
        var dialog = new NullDialogService(confirm: true);
        var viewModel = await CreateWithSessionAsync(dialog);
        var session = Assert.Single(viewModel.Sessions);
        session.IsRunning = true;

        await viewModel.RemoveSessionCommand.ExecuteAsync(session);

        Assert.Single(viewModel.Sessions);
        Assert.Null(dialog.LastConfirmTitle);
    }

    private static async Task<SocketDebugViewModel> CreateWithSessionAsync(IDialogService dialogService)
    {
        var viewModel = new SocketDebugViewModel(
            new TouchSocketSessionFactory(),
            new PollerProject(),
            new AddOnlyDialogService(dialogService));
        await viewModel.AddSessionCommand.ExecuteAsync(null);
        return viewModel;
    }

    /// <summary>新建会话按预设结果返回，其余对话框转给内层服务（用于删除确认）</summary>
    private sealed class AddOnlyDialogService(IDialogService inner) : IDialogService
    {
        public Task<ConnectionDialogResult?> ShowConnectionDialogAsync(ConnectionDialogViewModel viewModel) => inner.ShowConnectionDialogAsync(viewModel);

        public Task<bool> ShowConfirmAsync(string title, string message) => inner.ShowConfirmAsync(title, message);

        public Task<SocketSessionDialogResult?> ShowSocketSessionDialogAsync(SocketSessionDialogViewModel viewModel)
            => Task.FromResult<SocketSessionDialogResult?>(new SocketSessionDialogResult(
                string.Empty,
                new SocketSessionSettings { Kind = SocketSessionKind.TcpServer, Host = "0.0.0.0", Port = 9000 }));

        public Task<SerialSessionDialogResult?> ShowSerialSessionDialogAsync(SerialSessionDialogViewModel viewModel) => inner.ShowSerialSessionDialogAsync(viewModel);

        public Task<string?> PickSaveFilePathAsync(string suggestedFileName) => inner.PickSaveFilePathAsync(suggestedFileName);

        public Task<string?> PickOpenFilePathAsync(string title, IReadOnlyList<string>? patterns = null) => inner.PickOpenFilePathAsync(title, patterns);
    }
    private static SocketDebugViewModel CreateViewModel(StubSocketDialogService dialogService)
        => new(new TouchSocketSessionFactory(), new PollerProject(), dialogService);

    /// <summary>返回固定结果的对话框服务桩</summary>
    private sealed class StubSocketDialogService(SocketSessionDialogResult? result) : IDialogService
    {
        public Task<ConnectionDialogResult?> ShowConnectionDialogAsync(ConnectionDialogViewModel viewModel)
            => throw new NotSupportedException();

        public Task<bool> ShowConfirmAsync(string title, string message)
            => Task.FromResult(false);

        public Task<SocketSessionDialogResult?> ShowSocketSessionDialogAsync(SocketSessionDialogViewModel viewModel)
            => Task.FromResult(result);

        public Task<SerialSessionDialogResult?> ShowSerialSessionDialogAsync(SerialSessionDialogViewModel viewModel)
            => Task.FromResult<SerialSessionDialogResult?>(null);

        public Task<string?> PickSaveFilePathAsync(string suggestedFileName)
            => Task.FromResult<string?>(null);

        public Task<string?> PickOpenFilePathAsync(string title, IReadOnlyList<string>? patterns = null)
            => Task.FromResult<string?>(null);
    }
}
