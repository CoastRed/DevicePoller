using DevicePoller.Core.Configuration;
using DevicePoller.Services;
using DevicePoller.ViewModels;

namespace DevicePoller.Core.Tests.TestDoubles;

/// <summary>对话框桩：连接与网络会话对话框恒返回 null，确认对话框返回构造时给定的值</summary>
public sealed class NullDialogService : IDialogService
{
    public NullDialogService() : this(false)
    {
    }

    public NullDialogService(bool confirm) => _confirm = confirm;

    private readonly bool _confirm;

    public Task<ConnectionDialogResult?> ShowConnectionDialogAsync(ConnectionDialogViewModel viewModel)
        => Task.FromResult<ConnectionDialogResult?>(null);

    public Task<bool> ShowConfirmAsync(string title, string message)
        => Task.FromResult(_confirm);

    /// <summary>网络会话对话框按取消处理</summary>
    public Task<SocketSessionDialogResult?> ShowSocketSessionDialogAsync(SocketSessionDialogViewModel viewModel)
        => Task.FromResult<SocketSessionDialogResult?>(null);

}