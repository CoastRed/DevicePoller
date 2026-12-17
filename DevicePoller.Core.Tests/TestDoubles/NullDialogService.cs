using DevicePoller.Services;
using DevicePoller.ViewModels.Dialogs;

namespace DevicePoller.Core.Tests.TestDoubles;

/// <summary>对话框桩：连接与会话对话框按预设结果返回，确认对话框返回构造时给定的值</summary>
public sealed class NullDialogService : IDialogService
{
    public NullDialogService() : this(false)
    {
    }

    public NullDialogService(bool confirm) => _confirm = confirm;

    private readonly bool _confirm;

    /// <summary>连接对话框预设结果，未指定视为取消</summary>
    public ConnectionDialogResult? ConnectionResult { get; set; }

    public Task<ConnectionDialogResult?> ShowConnectionDialogAsync(ConnectionDialogViewModel viewModel)
        => Task.FromResult(ConnectionResult);

    /// <summary>最近一次确认框的标题与正文，供断言文案</summary>
    public string? LastConfirmTitle { get; private set; }

    public string? LastConfirmMessage { get; private set; }

    public Task<bool> ShowConfirmAsync(string title, string message)
    {
        LastConfirmTitle = title;
        LastConfirmMessage = message;
        return Task.FromResult(_confirm);
    }

    /// <summary>更新提示对话框：返回测试指定的选择，未指定视为稍后</summary>
    public bool UpdatePromptResult { get; set; }

    /// <summary>更新提示对话框桩实现</summary>
    public Task<bool> ShowUpdatePromptAsync(string title, string message)
        => Task.FromResult(UpdatePromptResult);

    /// <summary>网络会话对话框按取消处理</summary>
    public Task<SocketSessionDialogResult?> ShowSocketSessionDialogAsync(SocketSessionDialogViewModel viewModel)
        => Task.FromResult<SocketSessionDialogResult?>(null);

    /// <summary>串口会话对话框预设结果，未指定视为取消</summary>
    public SerialSessionDialogResult? SerialSessionResult { get; set; }

    /// <summary>串口会话对话框桩实现</summary>
    public Task<SerialSessionDialogResult?> ShowSerialSessionDialogAsync(SerialSessionDialogViewModel viewModel)
        => Task.FromResult(SerialSessionResult);

    /// <summary>保存文件对话框：返回测试指定的路径，未指定视为取消</summary>
    public string? SaveFilePath { get; set; }

    /// <summary>打开文件对话框：返回测试指定的路径，未指定视为取消</summary>
    public string? OpenFilePath { get; set; }

    /// <summary>保存文件对话框桩实现</summary>
    public Task<string?> PickSaveFilePathAsync(string suggestedFileName)
        => Task.FromResult(SaveFilePath);

    /// <summary>打开文件对话框桩实现</summary>
    public Task<string?> PickOpenFilePathAsync(string title, IReadOnlyList<string>? patterns = null)
        => Task.FromResult(OpenFilePath);
}