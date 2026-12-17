using Avalonia.Controls;
using Avalonia.Input;
using DevicePoller.ViewModels.Plc;
using DevicePoller.Views.Mobile;

namespace DevicePoller.Views.Plc;

/// <summary>移动端监控分组页：点位卡片列表（实时值 + 失败高亮）→ 点位详情页</summary>
public partial class MonitorGroupMobileView : UserControl
{
    public MonitorGroupMobileView()
    {
        InitializeComponent();
    }

    private async void OnPointTapped(object? sender, TappedEventArgs e)
    {
        if (MobilePage.FindListItem<MonitorPointRow>(e.Source) is not { } point)
        {
            return;
        }

        await MobilePage.PushAsync(this, point, string.IsNullOrWhiteSpace(point.Name) ? $"{point.AreaDisplay} {point.Address}" : point.Name);
    }
}