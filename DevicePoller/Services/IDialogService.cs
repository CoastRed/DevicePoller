using DevicePoller.ViewModels.Dialogs;

namespace DevicePoller.Services;

/// <summary>模态对话框服务（桌面端实现；移动端发布时另行适配）</summary>
public interface IDialogService
{
    /// <summary>显示新建连接对话框；返回 null 表示用户取消</summary>
    Task<ConnectionDialogResult?> ShowConnectionDialogAsync(ConnectionDialogViewModel viewModel);

    /// <summary>显示删除确认对话框；返回 true 表示确认执行</summary>
    Task<bool> ShowConfirmAsync(string title, string message);

    /// <summary>显示非破坏性操作的确认框（按钮用指定文案、不带删除提示）；默认实现退回删除样式</summary>
    Task<bool> ShowActionConfirmAsync(string title, string message, string confirmText)
        => ShowConfirmAsync(title, message);

    /// <summary>显示新版本提示对话框；返回 true 表示立即更新，false 表示稍后</summary>
    Task<bool> ShowUpdatePromptAsync(string title, string message)
        => Task.FromResult(false);

    /// <summary>显示新建网络调试会话对话框；返回 null 表示用户取消</summary>
    Task<SocketSessionDialogResult?> ShowSocketSessionDialogAsync(SocketSessionDialogViewModel viewModel);

    /// <summary>显示新建串口调试会话对话框；返回 null 表示用户取消</summary>
    Task<SerialSessionDialogResult?> ShowSerialSessionDialogAsync(SerialSessionDialogViewModel viewModel);

    /// <summary>弹出保存文件对话框（默认文本文件）；返回选择的本地路径，取消返回 null</summary>
    Task<string?> PickSaveFilePathAsync(string suggestedFileName);

    /// <summary>弹出自定义类型保存文件对话框；返回选择的本地路径，取消返回 null</summary>
    Task<string?> PickSaveFilePathAsync(
        string suggestedFileName,
        string defaultExtension,
        string fileTypeLabel,
        IReadOnlyList<string> patterns)
        => PickSaveFilePathAsync(suggestedFileName);

    /// <summary>弹出打开文件对话框；返回选择的本地路径，取消返回 null</summary>
    Task<string?> PickOpenFilePathAsync(string title, IReadOnlyList<string>? patterns = null);

    /// <summary>
    /// 弹出保存文件对话框并以可写流返回目标文件；取消返回 null。
    /// 默认实现桥接路径版（按所选路径创建文件）；移动端覆写为系统选择器返回的流（Android 上选择器给的是 content://，取不到本地路径）
    /// </summary>
    async Task<Stream?> OpenSaveFileAsync(string name, string defaultExtension, string fileTypeLabel, IReadOnlyList<string> patterns)
    {
        var path = await PickSaveFilePathAsync(name, defaultExtension, fileTypeLabel, patterns).ConfigureAwait(false);
        return string.IsNullOrWhiteSpace(path) ? null : File.Create(path);
    }

    /// <summary>弹出打开文件对话框并以只读流返回所选文件及其显示名；取消返回 null。默认实现桥接路径版（流由调用方释放）</summary>
    async Task<(Stream Stream, string Name)?> OpenReadFileAsync(string title, IReadOnlyList<string>? patterns = null)
    {
        var path = await PickOpenFilePathAsync(title, patterns).ConfigureAwait(false);
        return string.IsNullOrWhiteSpace(path) ? null : (File.OpenRead(path), Path.GetFileName(path));
    }
}