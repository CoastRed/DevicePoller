using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Input;
using DevicePoller.ViewModels.Plc;
using DevicePoller.Views.Mobile;

namespace DevicePoller.Views.Plc;

/// <summary>移动端监控页：标签筛选与新增点位入口 → 分组列表（卡片右侧可删除该连接下全部点位）→ 分组点位页 → 点位详情页（监控运行中禁止增删与改筛选）</summary>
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

    private async void OnTagFilterClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PlcMonitorViewModel { IsAnyRunning: false } viewModel)
        {
            await TagFilterPickerView.PushAsync(this, viewModel);
        }
    }

    private async void OnAddPointClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PlcMonitorViewModel { IsAnyRunning: false } viewModel)
        {
            await MonitorPointFormView.PushAsync(this, viewModel, lockSource: false);
        }
    }

    // 删除卡片所在连接下的全部监控点位：确认框由 ViewModel 命令弹出；分组监控中不可用
    private async void OnDeletePointsClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control anchor
            || MobilePage.FindItem<MonitorGroupViewModel>(anchor) is not { } group
            || DataContext is not PlcMonitorViewModel { RequestClearGroupPointsCommand: { } command }
            || !command.CanExecute(group))
        {
            return;
        }

        await command.ExecuteAsync(group);
    }
}