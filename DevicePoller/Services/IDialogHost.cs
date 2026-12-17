using Avalonia.Controls;
using DevicePoller.Views.Dialogs;

namespace DevicePoller.Services;

/// <summary>移动端模态覆盖层宿主：对话框服务经它在主视图内呈现表单 / 确认框，不依赖多窗口</summary>
public interface IDialogHost
{
    /// <summary>是否已挂载到主视图的覆盖层；未挂载时对话框服务按取消处理</summary>
    bool IsAttached { get; }

    /// <summary>是否有对话框正在显示</summary>
    bool IsOpen { get; }

    /// <summary>覆盖层所在的顶层控件，供文件选择器使用；未挂载为 null</summary>
    TopLevel? TopLevel { get; }

    /// <summary>显示对话框外壳，返回的任务在关闭时完成</summary>
    Task ShowAsync(DialogSheet sheet);

    /// <summary>关闭当前对话框</summary>
    void Close();

    /// <summary>请求取消（返回键 / 关闭按钮）；由表单决定是否先确认放弃修改</summary>
    void RequestCancel();
}
