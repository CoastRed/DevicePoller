using Avalonia.Controls;
using DevicePoller.ViewModels;

namespace DevicePoller.Views;

public partial class PlcMonitorView : UserControl
{
    public PlcMonitorView()
    {
        InitializeComponent();
    }

    /// <summary>搜索框文本变化兜底：绕过绑定时序直接驱动过滤刷新</summary>
    private void OnSearchTextChanged(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is PlcMonitorViewModel viewModel)
        {
            viewModel.RefreshMonitorFilter();
        }
    }
}
