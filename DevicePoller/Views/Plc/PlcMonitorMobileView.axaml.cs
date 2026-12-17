using Avalonia.Controls;
using Avalonia.Input;
using DevicePoller.ViewModels.Plc;
using DevicePoller.Views.Mobile;

namespace DevicePoller.Views.Plc;

/// <summary>移动端监控页：监控分组列表 → 分组点位页 → 点位详情页（移动端暂不提供写入脚本）</summary>
public partial class PlcMonitorMobileView : UserControl
{
    public PlcMonitorMobileView()
    {
        InitializeComponent();
    }

    private async void OnGroupTapped(object? sender, TappedEventArgs e)
    {
        if (MobilePage.FindListItem<MonitorGroupViewModel>(e.Source) is not { } group)
        {
            return;
        }

        await MobilePage.PushAsync(this, group, group.ConnectionName);
    }
}