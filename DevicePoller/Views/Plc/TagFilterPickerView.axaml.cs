using Avalonia.Controls;
using Avalonia.Interactivity;
using DevicePoller.ViewModels.Plc;
using DevicePoller.Views.Mobile;

namespace DevicePoller.Views.Plc;

/// <summary>移动端标签筛选页（DataContext 为 PlcMonitorViewModel）：多选列表复用桌面 TagFilters，勾选即生效，底栏清空 / 完成</summary>
public partial class TagFilterPickerView : UserControl
{
    public TagFilterPickerView()
    {
        InitializeComponent();
    }

    /// <summary>全屏压入标签筛选页</summary>
    public static Task PushAsync(Control source, PlcMonitorViewModel viewModel)
        => MobilePage.PushFullscreenAsync(source, new TagFilterPickerView { DataContext = viewModel });

    private async void OnCloseClicked(object? sender, RoutedEventArgs e) => await MobilePage.PopAsync(this);

    private void OnClearClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not PlcMonitorViewModel viewModel)
        {
            return;
        }

        foreach (var item in viewModel.TagFilters)
        {
            item.IsChecked = false;
        }
    }
}