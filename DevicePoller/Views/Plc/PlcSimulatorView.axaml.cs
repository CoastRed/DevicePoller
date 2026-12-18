using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using DevicePoller.Services;
using DevicePoller.ViewModels.Plc;

namespace DevicePoller.Views.Plc;

public partial class PlcSimulatorView : UserControl
{
    #region 字段与构造

    private DispatcherTimer? _sidebarCloseTimer;
    private bool _sidebarInitialStateApplied;

    /// <summary>页面宽度低于该值时视为窄布局，与 XAML 容器查询的断点保持一致</summary>
    private const double NarrowWidth = 900;

    public PlcSimulatorView()
    {
        InitializeComponent();
        SidebarToggle.IsCheckedChanged += (_, _) => UpdateSidebarState();
        KeyDown += OnViewKeyDown;
        UpdateSidebarState();
    }

    #endregion

    #region 生命周期

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != BoundsProperty || _sidebarInitialStateApplied || Bounds.Width <= 0)
        {
            return;
        }

        _sidebarInitialStateApplied = true;
        // 平板竖屏下配置栏展开会占掉大半宽度，列表卡片的操作按钮被挤出屏幕：首次布局先收起，由用户按需打开
        if (FormFactor.DeviceClass == DeviceClass.Tablet && Bounds.Width < NarrowWidth)
        {
            SidebarToggle.IsChecked = false;
        }
    }

    #endregion

    #region 私有方法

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

    /// <summary>底栏关闭按钮收起一键写入脚本弹框</summary>
    private void OnCloseWriteScriptDialogClick(object? sender, RoutedEventArgs e)
        => WriteScriptDialogToggle.IsChecked = false;

    /// <summary>按 Esc 收起已打开的页面内弹框</summary>
    private void OnViewKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape)
        {
            return;
        }

        if (DataContext is PlcSimulatorViewModel { IsPointScriptDialogOpen: true, SelectedScriptPoint: { } editor })
        {
            e.Handled = true;
            editor.CancelCommand.Execute(null);
            return;
        }

        if (WriteScriptDialogToggle.IsChecked == true)
        {
            e.Handled = true;
            WriteScriptDialogToggle.IsChecked = false;
        }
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

    #endregion
}
