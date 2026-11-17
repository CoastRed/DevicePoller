using Avalonia.Controls;
using DevicePoller.ViewModels;

namespace DevicePoller.Views;

public partial class PlcSimulatorView : UserControl
{
    public PlcSimulatorView()
    {
        InitializeComponent();
    }

    /// <summary>搜索框输入兜底刷新筛选（绕过绑定时序）</summary>
    private void OnSearchTextChanged(object? sender, TextChangedEventArgs e)
        => (DataContext as PlcSimulatorViewModel)?.RefreshFilter();
}
