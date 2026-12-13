using Avalonia.Controls;
using DevicePoller.ViewModels.Plc;

namespace DevicePoller.Views.Plc;

public partial class PlcMonitorView : UserControl
{
    public PlcMonitorView()
    {
        InitializeComponent();
    }

    /// <summary>打开脚本弹框时刷新可选点位并同步步骤失效状态</summary>
    private void OnScriptManagerToggleChanged(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is PlcMonitorViewModel viewModel)
        {
            viewModel.RefreshWritePointOptions();
        }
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
