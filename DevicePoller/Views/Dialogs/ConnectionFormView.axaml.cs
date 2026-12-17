using Avalonia.Controls;

namespace DevicePoller.Views.Dialogs;

/// <summary>连接新建 / 编辑表单字段区：桌面窗口与移动端覆盖层共用，DataContext 为 ConnectionDialogViewModel</summary>
public partial class ConnectionFormView : UserControl
{
    public ConnectionFormView()
    {
        InitializeComponent();
    }

    /// <summary>打开时把焦点放到名称输入框</summary>
    public void FocusNameInput() => NameInput.Focus();
}
