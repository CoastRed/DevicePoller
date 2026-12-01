using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using Avalonia.Animation;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Configuration;
using DevicePoller.Localization;
using DevicePoller.Navigation;

namespace DevicePoller.ViewModels;

/// <summary>
/// 应用外壳：汉堡菜单导航（PLC 分组 + 无下级的设置直连菜单）
/// 页面逻辑在 PlcClientViewModel、PlcMonitorViewModel 与 PlcSimulatorViewModel
/// </summary>
public partial class MainViewModel : ViewModelBase
{
    #region 字段与构造

    /// <summary>工程文件路径（工作目录）</summary>
    public const string ProjectPath = "DevicePoller.project.json";

    /// <summary>侧边栏收起宽度</summary>
    public const double CollapsedPaneWidth = 84;

    /// <summary>侧边栏默认展开宽度</summary>
    public const double DefaultPaneWidth = 270;

    /// <summary>侧边栏最小宽度</summary>
    public const double MinPaneWidth = 232;

    /// <summary>侧边栏最大宽度</summary>
    public const double MaxPaneWidth = 400;

    /// <summary>目的地内部页面过渡动画时长（与顶层淡入风格一致）</summary>
    public static readonly TimeSpan PageTransitionDuration = TimeSpan.FromMilliseconds(200);

    private readonly IShellNavigationService? _navigationService;

    public MainViewModel(
        PlcClientViewModel client,
        PlcSimulatorViewModel simulator,
        PlcMonitorViewModel monitor,
        ConfigViewModel config,
        PollerProject project,
        IShellNavigationService? navigationService = null)
    {
        Client = client;
        Simulator = simulator;
        Monitor = monitor;
        Config = config;
        _navigationService = navigationService;
        Config.LogLevelChanged += (_, _) => SaveProject();

        var plcNavItems = new NavItemViewModel[]
        {
            new(Strings.Get("Main_TabClient"), Strings.Get("Main_ClientDescription"), Client, 0),
            new(Strings.Get("Main_TabMonitor"), Strings.Get("Main_MonitorDescription"), Monitor, 1),
            new(Strings.Get("Main_TabSimulator"), Strings.Get("Main_SimulatorDescription"), Simulator, 2),
        };
        var settingsNavItem = new NavItemViewModel(Strings.Get("Main_Settings"), Strings.Get("Config_Description"), Config);
        NavigationGroups =
        [
            new NavGroupViewModel(Strings.Get("Main_PlcGroup"), plcNavItems),
            new NavGroupViewModel(Strings.Get("Main_Settings"), [settingsNavItem], isDirectLink: true),
        ];
        NavItems = new(plcNavItems) { settingsNavItem };
        foreach (var item in NavItems)
        {
            (item.PageHost, item.Navigator) = CreatePageHost(item.Page);
        }
        SetGroupExpansion(false);
        SelectedNavItem = NavItems[0];
        Client.ProjectChanged += (s, e) => SaveProject();
        Monitor.ProjectChanged += (s, e) => SaveProject();
        Simulator.ProjectChanged += (s, e) => SaveProject();
    }

    #endregion

    #region 页面与导航

    /// <summary>PLC客户端管理页</summary>
    public PlcClientViewModel Client { get; }

    /// <summary>PLC模拟器页</summary>
    public PlcSimulatorViewModel Simulator { get; }

    /// <summary>PLC点位监控页</summary>
    public PlcMonitorViewModel Monitor { get; }

    /// <summary>应用配置页</summary>
    public ConfigViewModel Config { get; }

    /// <summary>汉堡菜单一级导航分组</summary>
    public IReadOnlyList<NavGroupViewModel> NavigationGroups { get; }

    /// <summary>全部一级导航项（PLC 子菜单 + 设置直连项）</summary>
    public ObservableCollection<NavItemViewModel> NavItems { get; }

    /// <summary>当前选中的导航项</summary>
    [ObservableProperty]
    public partial NavItemViewModel? SelectedNavItem { get; set; }

    /// <summary>汉堡菜单展开状态</summary>
    [ObservableProperty]
    public partial bool IsPaneOpen { get; set; } = false;

    /// <summary>侧边栏当前宽度</summary>
    [ObservableProperty]
    public partial double PaneWidth { get; set; } = CollapsedPaneWidth;

    /// <summary>展开态上一次使用的侧边栏宽度</summary>
    [ObservableProperty]
    public partial double ExpandedPaneWidth { get; set; } = DefaultPaneWidth;

    partial void OnSelectedNavItemChanged(NavItemViewModel? value)
    {
        // 展开态保留侧栏，让滑动指示器完成过渡；收起态悬浮选择后仍保持图标栏
        CloseFlyouts();
        if (value?.Navigator is { } navigator)
        {
            _navigationService?.Activate(navigator);
        }
    }

    #endregion

    #region 命令

    /// <summary>展开/收起汉堡菜单</summary>
    [RelayCommand]
    private void TogglePane()
    {
        CloseFlyouts();
        if (IsPaneOpen)
        {
            ClosePane();
            return;
        }

        SetGroupExpansion(true);
        IsPaneOpen = true;
        PaneWidth = ExpandedPaneWidth;
    }

    /// <summary>拖动边缘时更新侧边栏宽度</summary>
    public void UpdatePaneWidth(double width)
    {
        var clampedWidth = Math.Clamp(width, MinPaneWidth, MaxPaneWidth);
        ExpandedPaneWidth = clampedWidth;
        if (IsPaneOpen)
        {
            PaneWidth = clampedWidth;
        }
    }

    /// <summary>关闭全部收起态悬浮菜单</summary>
    private void CloseFlyouts()
    {
        foreach (var group in NavigationGroups)
        {
            group.IsFlyoutOpen = false;
        }
    }

    /// <summary>收起侧边栏并同步宽度</summary>
    private void ClosePane()
    {
        SetGroupExpansion(false);
        IsPaneOpen = false;
        PaneWidth = CollapsedPaneWidth;
    }

    /// <summary>按侧边栏状态折叠或展开全部一级分组</summary>
    private void SetGroupExpansion(bool isExpanded)
    {
        foreach (var group in NavigationGroups)
        {
            group.IsExpanded = isExpanded;
        }
    }

    /// <summary>保存工程（连接、轮询、监控点位、日志等级）</summary>
    [RelayCommand]
    private void SaveProject()
    {
        var project = new PollerProject
        {
            Log = { MinimumLevel = Config.LogLevel },
            Connections = Client.ExportConnections(),
            MonitorGroups = Monitor.ExportMonitorGroups(),
            MonitorWriteScripts = Monitor.ExportMonitorWriteScripts(),
            Simulator = Simulator.ExportSimulatorConfig(),
        };
        PollerProjectStore.Save(project, ProjectPath);
    }

    #endregion

    #region 私有方法

    /// <summary>从工程文件加载（App 启动时调用）</summary>
    public static PollerProject LoadProjectOrDefault()
        => File.Exists(ProjectPath) ? PollerProjectStore.Load(ProjectPath) : new PollerProject();

    /// <summary>为页面 ViewModel 创建独立返回栈宿主（NavigationPage + 淡入过渡）</summary>
    private static (NavigationPage Host, PageNavigator Navigator) CreatePageHost(ViewModelBase page)
    {
        var host = new NavigationPage
        {
            Content = new DestinationPage(page),
            PageTransition = new CrossFade(PageTransitionDuration),
        };
        return (host, new PageNavigator(host));
    }

    #endregion
}
