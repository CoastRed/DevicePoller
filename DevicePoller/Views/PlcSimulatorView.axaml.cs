using Avalonia.Controls;
using Avalonia.Input;
using DevicePoller.ViewModels;

namespace DevicePoller.Views;

public partial class PlcSimulatorView : UserControl
{
    public PlcSimulatorView()
    {
        InitializeComponent();
    }

    /// <summary>分组卡片展开/收起点击层（直接指针事件，不依赖按钮模板）</summary>
    private void OnExpandTogglePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Border { DataContext: VirtualPlcViewModel vm })
        {
            vm.ToggleExpandedCommand.Execute(null);
        }
    }

    /// <summary>搜索框输入兜底刷新筛选（绕过绑定时序）</summary>
    private void OnSearchTextChanged(object? sender, TextChangedEventArgs e)
        => (DataContext as PlcSimulatorViewModel)?.RefreshFilter();
}
