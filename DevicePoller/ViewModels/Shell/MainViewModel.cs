using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Animation;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Serial;
using DevicePoller.Localization;
using DevicePoller.Navigation;
using DevicePoller.Services;
using DevicePoller.ViewModels.Base;
using DevicePoller.ViewModels.Plc;
using DevicePoller.ViewModels.Serial;
using DevicePoller.ViewModels.Settings;
using DevicePoller.ViewModels.Socket;
using RentADeveloper.ResXLocalization;

namespace DevicePoller.ViewModels.Shell;

/// <summary>
/// 应用外壳：汉堡菜单导航（PLC 分组 + 通信调试分组[网络调试/串口调试] + 无下级的设置直连菜单）
/// </summary>
public partial class MainViewModel : LocalizationAwareViewModelBase
{
    #region 字段与构造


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
    private readonly NavGroupViewModel? _commGroup;
    private readonly NavItemViewModel? _socketNavItem;
    private readonly NavItemViewModel? _serialNavItem;
    private readonly NavItemViewModel _settingsNavItem;
    private readonly IDialogService? _dialogService;
    private readonly IProjectStore _projectStore;

    // 导入工程后或工程版本高于本程序时停止保存，避免覆盖掉存储中的内容
    private bool _savingSuspended;
    private readonly bool _projectIsNewer;

    public MainViewModel(
        PlcClientViewModel client,
        PlcSimulatorViewModel simulator,
        PlcMonitorViewModel monitor,
        ConfigViewModel config,
        PollerProject project,
        IProjectStore projectStore,
        SocketDebugViewModel? socketDebug = null,
        IShellNavigationService? navigationService = null,
        SerialDebugViewModel? serialDebug = null,
        IDialogService? dialogService = null)
    {
        Client = client;
        Simulator = simulator;
        Monitor = monitor;
        Config = config;
        SocketDebug = socketDebug ?? new SocketDebugViewModel(
            new Core.Socket.TouchSocket.TouchSocketSessionFactory(), project);
        SerialDebug = serialDebug ?? new SerialDebugViewModel(
            new SystemSerialSessionFactory(), new SystemSerialPortEnumerator(), project);
        _navigationService = navigationService;
        _dialogService = dialogService;
        _projectStore = projectStore;
        _projectIsNewer = project.SchemaVersion > PollerProjectStore.CurrentSchemaVersion;
        _savingSuspended = _projectIsNewer;
        Config.CaptureProject = BuildProject;
        Config.ApplyImportedProject = ApplyImportedProject;
        Config.LogLevelChanged += (_, _) => SaveProject();
        Config.HexValuesEnabledChanged += (_, _) => SaveProject();
        Config.LanguageChanged += (_, _) => SaveProject();
        Config.ThemeChanged += (_, _) => SaveProject();
        Config.AutoCheckChanged += (_, _) => SaveProject();
        Config.BeforeRestart = PrepareForRestartAsync;

        var plcNavItems = new NavItemViewModel[]
        {
            new(LangStrings.Get("Main_TabClient"), LangStrings.Get("Main_ClientDescription"), Client, 0),
            new(LangStrings.Get("Main_TabMonitor"), LangStrings.Get("Main_MonitorDescription"), Monitor, 1),
            new(LangStrings.Get("Main_TabSimulator"), LangStrings.Get("Main_SimulatorDescription"), Simulator, 2),
        };
        _settingsNavItem = new NavItemViewModel(LangStrings.Get("Main_Settings"), LangStrings.Get("Config_Description"), Config);
        var groups = new List<NavGroupViewModel>
        {
            new(LangStrings.Get("Main_PlcGroup"), plcNavItems),
        };
        NavItems = new(plcNavItems);

        // 浏览器端无原生 TCP/UDP 与串口能力，隐藏整个通信调试分组；移动端保留网络调试、隐藏串口调试
        if (!OperatingSystem.IsBrowser())
        {
            var commNavItems = new List<NavItemViewModel>();
            _socketNavItem = new NavItemViewModel(LangStrings.Get("Main_TabSocket"), LangStrings.Get("Socket_Description"), SocketDebug, 0);
            commNavItems.Add(_socketNavItem);
            NavItems.Add(_socketNavItem);

            if (!OperatingSystem.IsAndroid() && !OperatingSystem.IsIOS())
            {
                _serialNavItem = new NavItemViewModel(LangStrings.Get("Main_TabSerial"), LangStrings.Get("Serial_Description"), SerialDebug, 1);
                commNavItems.Add(_serialNavItem);
                NavItems.Add(_serialNavItem);
            }

            _commGroup = new NavGroupViewModel(LangStrings.Get("Main_CommGroup"), commNavItems);
            groups.Add(_commGroup);
        }

        groups.Add(new NavGroupViewModel(LangStrings.Get("Main_Settings"), [_settingsNavItem], isDirectLink: true));
        NavItems.Add(_settingsNavItem);
        NavigationGroups = groups;

        SelectedNavItem = NavItems[0];
        // 删除连接的确认文案需要知道将级联删除的监控点位数
        Client.DependentPointCountProvider = connection => Monitor.CountPointsFor(connection.Name);
        Client.ProjectChanged += (s, e) => SaveProject();
        Monitor.ProjectChanged += (s, e) => SaveProject();
        Simulator.ProjectChanged += (s, e) => SaveProject();
        SocketDebug.ProjectChanged += (s, e) => SaveProject();
        SerialDebug.ProjectChanged += (s, e) => SaveProject();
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

    /// <summary>串口调试页</summary>
    public SerialDebugViewModel SerialDebug { get; }

    /// <summary>网络调试导航项（浏览器端不加入导航时为 null）</summary>
    public NavItemViewModel? SocketDebugNavItem => _socketNavItem;

    /// <summary>串口调试导航项（浏览器/移动端不加入导航时为 null）</summary>
    public NavItemViewModel? SerialDebugNavItem => _serialNavItem;

    /// <summary>应用配置页</summary>
    public ConfigViewModel Config { get; }

    /// <summary>汉堡菜单一级导航分组</summary>
    public IReadOnlyList<NavGroupViewModel> NavigationGroups { get; }

    /// <summary>全部一级导航项（PLC + 通信调试 + 设置直连项）</summary>
    public ObservableCollection<NavItemViewModel> NavItems { get; }

    /// <summary>当前选中的导航项</summary>
    [ObservableProperty]
    public partial NavItemViewModel? SelectedNavItem { get; set; }

    /// <summary>汉堡菜单展开状态</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanResizePane))]
    public partial bool IsPaneOpen { get; set; } = false;

    /// <summary>侧边栏当前宽度</summary>
    [ObservableProperty]
    public partial double PaneWidth { get; set; } = CollapsedPaneWidth;

    /// <summary>展开态上一次使用的侧边栏宽度</summary>
    [ObservableProperty]
    public partial double ExpandedPaneWidth { get; set; } = DefaultPaneWidth;

    /// <summary>是否使用手机外壳（顶栏 + 底部 Tab）；桌面与平板使用侧栏，按设备档位在启动时确定，旋转不切换</summary>
    public bool IsPhoneShell => FormFactor.DeviceClass == DeviceClass.Phone;

    /// <summary>是否为触控平板（侧栏拖宽把手仅鼠标可用，触控时隐藏）</summary>
    public bool IsTouchShell => FormFactor.DeviceClass == DeviceClass.Tablet;

    /// <summary>侧栏拖宽把手是否可见：侧栏展开且非触控平板</summary>
    public bool CanResizePane => IsPaneOpen && !IsTouchShell;

    partial void OnSelectedNavItemChanged(NavItemViewModel? value)
    {
        // 展开态保留侧栏，让滑动指示器完成过渡；收起态悬浮选择后仍保持图标栏
        CloseFlyouts();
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

    /// <summary>拖动侧栏分隔条时更新宽度：裁剪到允许范围并记住展开态宽度，供 SplitterDragBehavior 回调</summary>
    [RelayCommand]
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

    /// <summary>保存工程到工程存储（连接、轮询、监控点位、网络与串口会话、日志等级与 hex 开关）</summary>
    [RelayCommand]
    private void SaveProject()
    {
        if (!_savingSuspended)
        {
            _projectStore.Save(BuildProject());
        }
    }

    /// <summary>由各页面当前内容组装完整工程</summary>
    private PollerProject BuildProject()
        => new()
        {
            Language = Localizer.Current.CurrentCulture.Equals(CultureInfo.InvariantCulture)
                ? string.Empty
                : Localizer.Current.CurrentCulture.Name,
            Log = { MinimumLevel = Config.LogLevel, HexValuesEnabled = Config.HexValuesEnabled },
            Theme = { Name = Config.Theme },
            Connections = Client.ExportConnections(),
            MonitorGroups = Monitor.ExportMonitorGroups(),
            MonitorWriteScripts = Monitor.ExportMonitorWriteScripts(),
            Simulator = Simulator.ExportSimulatorConfig(),
            SocketSessions = SocketDebug.ExportSocketSessions(),
            SerialSessions = SerialDebug.ExportSerialSessions(),
            Update = { AutoCheckEnabled = Config.IsAutoUpdateCheckEnabled },
            History = Monitor.ExportHistorySettings(),
        };

    // 语言、主题、日志、更新与历史保留设置属于本机偏好，不随导入覆盖
    private void ApplyImportedProject(PollerProject imported)
    {
        var current = BuildProject();
        imported.Language = current.Language;
        imported.Theme = current.Theme;
        imported.Log = current.Log;
        imported.Update = current.Update;
        imported.History = current.History;
        _projectStore.Save(imported);
        _savingSuspended = true;
    }

    /// <summary>工程版本高于本程序时提示本次修改不会保存</summary>
    public async Task WarnIfProjectIsNewerAsync(TimeSpan? delay = null)
    {
        if (!_projectIsNewer || _dialogService is null)
        {
            return;
        }

        await Task.Delay(delay ?? TimeSpan.FromSeconds(1));
        await _dialogService.ShowConfirmAsync(LangStrings.Get("Project_NewerTitle"), LangStrings.Get("Project_NewerMessage"));
    }

    /// <summary>当前目的地的返回栈是否可返回（移动端系统返回键用）</summary>
    public bool CanGoBack => _navigationService?.CanGoBack ?? false;

    /// <summary>弹出当前目的地返回栈的栈顶页面，栈底时静默忽略</summary>
    public Task GoBackAsync() => _navigationService?.GoBackAsync() ?? Task.CompletedTask;

    /// <summary>应用退出前安全关闭全部打开的串口与实时落盘文件流</summary>
    public Task CloseSerialSessionsAsync() => SerialDebug.CloseAllSessionsAsync();

    /// <summary>退出或重启更新前关闭全部串口与实时落盘流；超时或异常不阻止后续流程</summary>
    public async Task CleanupSessionsForExitAsync()
    {
        try
        {
            await Task.WhenAll(CloseSerialSessionsAsync(), SocketDebug.CloseAllFileLoggersAsync()).WaitAsync(TimeSpan.FromSeconds(1));
        }
        catch
        {
            // 超时或清理异常不阻止退出
        }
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

        if (_commGroup is { } commGroup)
        {
            commGroup.Header = LangStrings.Get("Main_CommGroup");
            if (_socketNavItem is not null)
            {
                _socketNavItem.Header = LangStrings.Get("Main_TabSocket");
                _socketNavItem.Description = LangStrings.Get("Socket_Description");
            }

            if (_serialNavItem is not null)
            {
                _serialNavItem.Header = LangStrings.Get("Main_TabSerial");
                _serialNavItem.Description = LangStrings.Get("Serial_Description");
            }
        }

        var settingsItem = settingsGroup.Children[0];
        settingsItem.Header = LangStrings.Get("Main_Settings");
        settingsItem.Description = LangStrings.Get("Config_Description");
    }

    /// <summary>重启应用以应用更新前：保存工程并关闭串口 / 落盘任务</summary>
    private async Task PrepareForRestartAsync()
    {
        SaveProject();
        await CleanupSessionsForExitAsync();
    }

    /// <summary>启动后延迟检查一次更新；发现新版本时弹窗询问，确认后跳转设置页并立即下载</summary>
    public async Task RunStartupUpdateCheckAsync(TimeSpan? delay = null)
    {
        if (!Config.IsAutoUpdateCheckEnabled || !Config.IsUpdateSupported)
        {
            return;
        }

        await Task.Delay(delay ?? TimeSpan.FromSeconds(5));
        var result = await Config.CheckForUpdateAsync();
        if (result.State != UpdateState.UpdateAvailable || _dialogService is null)
        {
            return;
        }

        var title = LangStrings.Format("Update_DialogTitle", result.Version ?? "-");
        var message = LangStrings.Format("Update_DialogMessage", result.Version ?? "-", result.SizeText);
        if (!await _dialogService.ShowUpdatePromptAsync(title, message))
        {
            return;
        }

        SelectedNavItem = _settingsNavItem;
        await Config.DownloadUpdateAsync();
    }


    /// <summary>视图切换目的地后激活其返回栈（返回键与深层页面压栈经导航服务作用于当前目的地）</summary>
    public void ActivateNavigator(IPageNavigator navigator) => _navigationService?.Activate(navigator);

    /// <summary>为页面 ViewModel 创建独立返回栈宿主（NavigationPage + 淡入过渡）；由 MainView 按视图实例调用，宿主不跨视图复用</summary>
    internal static (NavigationPage Host, PageNavigator Navigator) CreatePageHost(ViewModelBase page)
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