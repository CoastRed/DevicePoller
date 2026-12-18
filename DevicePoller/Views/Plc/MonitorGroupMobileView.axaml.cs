using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Input;
using DevicePoller.ViewModels.Plc;
using DevicePoller.Views.Mobile;

namespace DevicePoller.Views.Plc;

/// <summary>移动端监控分组页：点位卡片列表（实时值 + 失败高亮）→ 点位详情页；顶部可新增点位（锁定本分组连接）</summary>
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

    private async void OnAddPointClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MonitorGroupViewModel { Page: { IsAnyRunning: false } page } group)
        {
            return;
        }

        // 预选并锁定该分组连接；连接已不存在时退回可选择的表单
        var connection = page.SourceConnections.FirstOrDefault(c => c.Name == group.ConnectionName);
        page.SelectedSourceConnection = connection;
        await MonitorPointFormView.PushAsync(this, page, lockSource: connection is not null);
    }
}