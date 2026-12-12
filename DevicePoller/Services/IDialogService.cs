using DevicePoller.Core.Configuration;
using DevicePoller.ViewModels;

namespace DevicePoller.Services;

/// <summary>模态对话框服务（桌面端实现；移动端发布时另行适配）</summary>
public interface IDialogService
{
    /// <summary>显示新建连接对话框；返回 null 表示用户取消</summary>
    Task<ConnectionDialogResult?> ShowConnectionDialogAsync(ConnectionDialogViewModel viewModel);

    /// <summary>显示删除确认对话框；返回 true 表示确认执行</summary>
    Task<bool> ShowConfirmAsync(string title, string message);

    /// <summary>显示新建网络调试会话对话框；返回 null 表示用户取消</summary>
    Task<SocketSessionDialogResult?> ShowSocketSessionDialogAsync(SocketSessionDialogViewModel viewModel);

    /// <summary>弹出保存文件对话框；返回选择的本地路径，取消返回 null</summary>
    Task<string?> PickSaveFilePathAsync(string suggestedFileName);

}
