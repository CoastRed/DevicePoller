using Avalonia.Controls;
using Avalonia.Interactivity;
using DevicePoller.ViewModels.Plc;
using DevicePoller.Views.Mobile;

namespace DevicePoller.Views.Plc;

/// <summary>移动端监控点位详情页：实时值、单次读取、线圈 / 寄存器快捷写入与自定义写值，复用点位行命令；底部带确认删除点位</summary>
public partial class MonitorPointMobileView : UserControl
{
    public MonitorPointMobileView()
    {
        InitializeComponent();
    }

    // 确认并删除后点位已不存在，返回分组页
    private async void OnDeleteClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MonitorPointRow { Owner: { } group, RequestDeleteCommand: { } command } row
            || !command.CanExecute(row))
        {
            return;
        }

        await command.ExecuteAsync(row);
        if (!group.Points.Contains(row))
        {
            await MobilePage.PopAsync(this);
        }
    }
}