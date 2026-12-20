using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Input;
using DevicePoller.Localization;
using DevicePoller.ViewModels.Plc;
using DevicePoller.Views.Mobile;

namespace DevicePoller.Views.Plc;

/// <summary>移动端 PLC 客户端页：连接列表 → 点进详情为手机专用的 ConnectionMobileView；编辑 / 删除经卡片"更多"菜单</summary>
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

    // 命令以强类型从视图 DataContext 取，避免 MenuItem 的跨层反射式绑定
    private void OnMoreClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control anchor
            || MobilePage.FindItem<ConnectionViewModel>(anchor) is not { } connection
            || DataContext is not PlcClientViewModel viewModel)
        {
            return;
        }

        MobilePage.ShowCardMenu(
            anchor,
            new MobileMenuItem(LangStrings.Get("Main_Edit"), viewModel.EditConnectionCommand, connection),
            new MobileMenuItem(LangStrings.Get("Main_Remove"), viewModel.RemoveConnectionCommand, connection, IsDangerous: true));
    }
}
