using Avalonia.Controls;

namespace DevicePoller.Views.Dialogs;

/// <summary>网络会话新建表单字段区：桌面窗口与移动端覆盖层共用，DataContext 为 SocketSessionDialogViewModel</summary>
public partial class SocketSessionFormView : UserControl
{
    public SocketSessionFormView()
    {
        InitializeComponent();
    }

    /// <summary>打开时把焦点放到名称输入框</summary>
    public void FocusNameInput() => NameInput.Focus();
}
