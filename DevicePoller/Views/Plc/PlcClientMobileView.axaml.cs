using Avalonia.Controls;
using Avalonia.Input;
using DevicePoller.ViewModels.Plc;
using DevicePoller.Views.Mobile;

namespace DevicePoller.Views.Plc;

/// <summary>移动端 PLC 客户端页：连接列表 → 点进详情复用桌面 ConnectionView（编辑 / 删除按钮作用于最近点开的连接）</summary>
public partial class PlcClientMobileView : UserControl
{
    public PlcClientMobileView()
    {
        InitializeComponent();
    }

    private async void OnConnectionTapped(object? sender, TappedEventArgs e)
    {
        if (MobilePage.FindListItem<ConnectionViewModel>(e.Source) is not { } connection
            || DataContext is not PlcClientViewModel viewModel)
        {
            return;
        }

        viewModel.SelectedConnection = connection;
        await MobilePage.PushAsync(this, connection, connection.Name);
    }
}