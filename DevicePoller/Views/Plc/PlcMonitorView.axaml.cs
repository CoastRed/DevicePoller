using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using DevicePoller.ViewModels.Plc;

namespace DevicePoller.Views.Plc;

public partial class PlcMonitorView : UserControl
{
    public PlcMonitorView()
    {
        InitializeComponent();
        KeyDown += OnViewKeyDown;
    }

    /// <summary>打开脚本弹框时刷新可选点位并同步步骤失效状态</summary>
    private void OnScriptManagerToggleChanged(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PlcMonitorViewModel viewModel)
        {
            viewModel.RefreshWritePointOptions();
        }
    }

    /// <summary>底栏关闭按钮收起脚本弹框</summary>
    private void OnCloseScriptDialogClick(object? sender, RoutedEventArgs e)
        => ScriptManagerToggle.IsChecked = false;

    /// <summary>按 Esc 收起已打开的一键写入脚本弹框</summary>
    private void OnViewKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && ScriptManagerToggle.IsChecked == true)
        {
            e.Handled = true;
            ScriptManagerToggle.IsChecked = false;
        }
    }

    /// <summary>搜索框文本变化兜底：绕过绑定时序直接驱动过滤刷新</summary>
    private void OnSearchTextChanged(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PlcMonitorViewModel viewModel)
        {
            viewModel.RefreshMonitorFilter();
        }
    }
}