using Avalonia.Controls;
using DevicePoller.Core.Modbus;
using DevicePoller.Services;
using DevicePoller.ViewModels.Dialogs;

namespace DevicePoller.Views.Dialogs;

/// <summary>连接新建 / 编辑表单字段区：桌面窗口与移动端覆盖层共用，DataContext 为 ConnectionDialogViewModel</summary>
public partial class ConnectionFormView : UserControl
{
    public ConnectionFormView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => ApplyTransportOptions();
    }

    /// <summary>打开时把焦点放到名称输入框</summary>
    public void FocusNameInput() => NameInput.Focus();

    // 移动系统没有串口能力：只提供经网络的传输类型；编辑既有 RTU 连接时保留当前值并提示不支持
    private void ApplyTransportOptions()
    {
        if (DataContext is not ConnectionDialogViewModel viewModel)
        {
            return;
        }

        var isRtu = viewModel.IsRtu;
        var mobileOnly = FormFactor.IsMobileOS;
        TransportList.ItemsSource = mobileOnly && !isRtu
            ? [ModbusTransportDisplay.Tcp, ModbusTransportDisplay.RtuOverTcp]
            : ConnectionDialogViewModel.TransportDisplayOptions;
        SerialUnsupportedHint.IsVisible = mobileOnly && isRtu;
    }
}
