using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Input;
using DevicePoller.Localization;
using DevicePoller.ViewModels.Plc;
using DevicePoller.Views.Mobile;

namespace DevicePoller.Views.Plc;

/// <summary>移动端模拟器页：虚拟 PLC 列表（启动 / 停止、卡片"更多"删除）→ 寄存器页；底部新建 PLC</summary>
public partial class PlcSimulatorMobileView : UserControl
{
    public PlcSimulatorMobileView()
    {
        InitializeComponent();
    }

    private async void OnPlcTapped(object? sender, TappedEventArgs e)
    {
        if (MobilePage.FindListItem<VirtualPlcViewModel>(e.Source) is not { } plc)
        {
            return;
        }

        await MobilePage.PushAsync(this, plc, plc.Name);
    }

    private async void OnNewPlcClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PlcSimulatorViewModel viewModel)
        {
            await SimulatorPlcFormView.PushAsync(this, viewModel);
        }
    }

    // 删除走卡片自带的级联确认命令；命令以强类型从视图 DataContext 取
    private void OnMoreClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Control anchor && MobilePage.FindItem<VirtualPlcViewModel>(anchor) is { } plc)
        {
            MobilePage.ShowCardMenu(
                anchor,
                new MobileMenuItem(LangStrings.Get("Sim_RemovePlc"), plc.RemoveSelfCommand, IsDangerous: true));
        }
    }
}