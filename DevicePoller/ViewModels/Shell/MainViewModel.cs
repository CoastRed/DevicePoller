using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using RentADeveloper.ResXLocalization;
using System.IO;
using Avalonia.Animation;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Configuration;
using DevicePoller.Localization;
using DevicePoller.Navigation;
using DevicePoller.ViewModels.Base;
using DevicePoller.ViewModels.Plc;
using DevicePoller.ViewModels.Settings;
using DevicePoller.ViewModels.Socket;

namespace DevicePoller.ViewModels.Shell;

/// <summary>
/// 应用外壳：汉堡菜单导航（PLC 分组 + 无下级的设置直连菜单）
/// 页面逻辑在 PlcClientViewModel、PlcMonitorViewModel 与 PlcSimulatorViewModel
/// </summary>
public partial class MainViewModel : LocalizationAwareViewModelBase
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
    private readonly NavGroupViewModel? _socketGroup;

    public MainViewModel(
        PlcClientViewModel client,
        PlcSimulatorViewModel simulator,
        PlcMonitorViewModel monitor,
        ConfigViewModel config,
        PollerProject project,
        SocketDebugViewModel? socketDebug = null,
        IShellNavigationService? navigationService = null)
    {
        Client = client;
        Simulator = simulator;
        Monitor = monitor;
        Config = config;
        SocketDebug = socketDebug ?? new SocketDebugViewModel(
            new Core.Socket.TouchSocket.TouchSocketSessionFactory(), project);
        _navigationService = navigationService;
        Config.LogLevelChanged += (_, _) => SaveProject();
        Config.LanguageChanged += (_, _) => SaveProject();
        Config.ThemeChanged += (_, _) => SaveProject();

        var plcNavItems = new NavItemViewModel[]
        {
            new(LangStrings.Get("Main_TabClient"), LangStrings.Get("Main_ClientDescription"), Client, 0),
            new(LangStrings.Get("Main_TabMonitor"), LangStrings.Get("Main_MonitorDescription"), Monitor, 1),
            new(LangStrings.Get("Main_TabSimulator"), LangStrings.Get("Main_SimulatorDescription"), Simulator, 2),
        };
        var settingsNavItem = new NavItemViewModel(LangStrings.Get("Main_Settings"), LangStrings.Get("Config_Description"), Config);
        var groups = new List<NavGroupViewModel>
        {
            new(LangStrings.Get("Main_PlcGroup"), plcNavItems),
        };
        NavItems = new(plcNavItems);

        // 浏览器端无原生 TCP/UDP 能力，隐藏网络调试入口
        if (!OperatingSystem.IsBrowser())
        {
            var socketNavItems = new NavItemViewModel[]
            {
                new(LangStrings.Get("Main_TabSocket"), LangStrings.Get("Socket_Description"), SocketDebug, 0),
            };
            _socketGroup = new NavGroupViewModel(LangStrings.Get("Main_SocketGroup"), socketNavItems);
            groups.Add(_socketGroup);
            NavItems.Add(socketNavItems[0]);
        }

        groups.Add(new NavGroupViewModel(LangStrings.Get("Main_Settings"), [settingsNavItem], isDirectLink: true));
        NavItems.Add(settingsNavItem);
        NavigationGroups = groups;
        foreach (var item in NavItems)
        {
            (item.PageHost, item.Navigator) = CreatePageHost(item.Page);
        }
        SelectedNavItem = NavItems[0];
        Client.ProjectChanged += (s, e) => SaveProject();
        Monitor.ProjectChanged += (s, e) => SaveProject();
        Simulator.ProjectChanged += (s, e) => SaveProject();
        SocketDebug.ProjectChanged += (s, e) => SaveProject();
    }

    #endregion

    #region 页面与导航

    /// <summary>PLC客户端管理页</summary>
    public PlcClientViewModel Client { get; }

    /// <summary>PLC模拟器页</summary>
    public PlcSimulatorViewModel Simulator { get; }

    /// <summary>PLC点位监控页</summary>
    public PlcMonitorViewModel Monitor { get; }

    /// <summary>网络调试页</summary>
    public SocketDebugViewModel SocketDebug { get; }

    /// <summary>网络调试导航项（浏览器端不加入导航时为 null）</summary>
    public NavItemViewModel? SocketDebugNavItem => _socketGroup?.Children[0];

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
        CollapseGroups();
        IsPaneOpen = false;
        PaneWidth = CollapsedPaneWidth;
    }

    /// <summary>折叠全部一级分组</summary>
    private void CollapseGroups()
    {
        foreach (var group in NavigationGroups)
        {
            group.IsExpanded = false;
        }
    }

    /// <summary>保存工程（连接、轮询、监控点位、日志等级）</summary>
    [RelayCommand]
    private void SaveProject()
    {
        var project = new PollerProject
        {
            Language = Localizer.Current.CurrentCulture.Equals(CultureInfo.InvariantCulture)
                ? string.Empty
                : Localizer.Current.CurrentCulture.Name,
            Log = { MinimumLevel = Config.LogLevel },
            Connections = Client.ExportConnections(),
            MonitorGroups = Monitor.ExportMonitorGroups(),
            MonitorWriteScripts = Monitor.ExportMonitorWriteScripts(),
            Simulator = Simulator.ExportSimulatorConfig(),
            SocketSessions = SocketDebug.ExportSocketSessions(),
        };
        PollerProjectStore.Save(project, ProjectPath);
    }

    #endregion

    #region 私有方法

    /// <summary>语言热切换后刷新导航标题、说明与分组名</summary>
    protected override void OnCultureChangedCore()
    {
        var plcGroup = NavigationGroups[0];
        var settingsGroup = NavigationGroups[^1];
        plcGroup.Header = LangStrings.Get("Main_PlcGroup");
        settingsGroup.Header = LangStrings.Get("Main_Settings");

        var plcItems = plcGroup.Children;
        plcItems[0].Header = LangStrings.Get("Main_TabClient");
        plcItems[0].Description = LangStrings.Get("Main_ClientDescription");
        plcItems[1].Header = LangStrings.Get("Main_TabMonitor");
        plcItems[1].Description = LangStrings.Get("Main_MonitorDescription");
        plcItems[2].Header = LangStrings.Get("Main_TabSimulator");
        plcItems[2].Description = LangStrings.Get("Main_SimulatorDescription");

        if (_socketGroup is { } socketGroup)
        {
            socketGroup.Header = LangStrings.Get("Main_SocketGroup");
            socketGroup.Children[0].Header = LangStrings.Get("Main_TabSocket");
            socketGroup.Children[0].Description = LangStrings.Get("Socket_Description");
        }

        var settingsItem = settingsGroup.Children[0];
        settingsItem.Header = LangStrings.Get("Main_Settings");
        settingsItem.Description = LangStrings.Get("Config_Description");
    }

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
