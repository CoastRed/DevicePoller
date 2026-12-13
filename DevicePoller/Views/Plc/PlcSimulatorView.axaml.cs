using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using DevicePoller.ViewModels.Plc;

namespace DevicePoller.Views.Plc;

public partial class PlcSimulatorView : UserControl
{
    private DispatcherTimer? _sidebarCloseTimer;

    public PlcSimulatorView()
    {
        InitializeComponent();
        SidebarToggle.IsCheckedChanged += (_, _) => UpdateSidebarState();
        UpdateSidebarState();
    }

    /// <summary>侧边栏打开/关闭时使用宽度与透明度过渡</summary>
    private void UpdateSidebarState()
    {
        _sidebarCloseTimer?.Stop();
        if (SidebarToggle.IsChecked == true)
        {
            SidebarHost.IsVisible = true;
            SidebarHost.Classes.Remove("sidebarHostClosed");
            SidebarHost.Classes.Add("sidebarHostOpen");
            return;
        }

        SidebarHost.Classes.Remove("sidebarHostOpen");
        SidebarHost.Classes.Add("sidebarHostClosed");
        _sidebarCloseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(340) };
        _sidebarCloseTimer.Tick += (_, _) =>
        {
            if (SidebarToggle.IsChecked != true)
            {
                SidebarHost.IsVisible = false;
            }
            _sidebarCloseTimer?.Stop();
        };
        _sidebarCloseTimer.Start();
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
