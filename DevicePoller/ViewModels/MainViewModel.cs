using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Configuration;
using DevicePoller.Localization;

namespace DevicePoller.ViewModels;

/// <summary>
/// 应用外壳：汉堡菜单导航 + 固定配置入口
/// 页面逻辑在 PlcClientViewModel、PlcMonitorViewModel 与 PlcSimulatorViewModel
/// </summary>
public partial class MainViewModel : ViewModelBase
{
    #region 字段与构造

    /// <summary>工程文件路径（工作目录）</summary>
    public const string ProjectPath = "DevicePoller.project.json";

    public MainViewModel(
        PlcClientViewModel client,
        PlcSimulatorViewModel simulator,
        PlcMonitorViewModel monitor,
        ConfigViewModel config,
        PollerProject project)
    {
        Client = client;
        Simulator = simulator;
        Monitor = monitor;
        Config = config;
        Config.LogLevelChanged += (_, _) => SaveProject();

        NavItems =
        [
            new NavItemViewModel(Strings.Get("Main_TabClient"), Strings.Get("Main_ClientDescription"), Client),
            new NavItemViewModel(Strings.Get("Main_TabMonitor"), Strings.Get("Main_MonitorDescription"), Monitor),
            new NavItemViewModel(Strings.Get("Main_TabSimulator"), Strings.Get("Main_SimulatorDescription"), Simulator),
        ];
        ConfigNavItem = new NavItemViewModel(Strings.Get("Main_Config"), Strings.Get("Config_Description"), Config);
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

    /// <summary>汉堡菜单导航项</summary>
    public ObservableCollection<NavItemViewModel> NavItems { get; }

    /// <summary>抽屉底部固定配置入口（不进入功能导航列表）</summary>
    public NavItemViewModel ConfigNavItem { get; }

    /// <summary>当前选中的导航项</summary>
    [ObservableProperty]
    public partial NavItemViewModel? SelectedNavItem { get; set; }

    /// <summary>汉堡菜单展开状态</summary>
    [ObservableProperty]
    public partial bool IsPaneOpen { get; set; } = false;

    partial void OnSelectedNavItemChanged(NavItemViewModel? value)
    {
        // 选中页面后自动收起导航抽屉
        IsPaneOpen = false;
    }

    #endregion

    #region 命令

    /// <summary>展开/收起汉堡菜单</summary>
    [RelayCommand]
    private void TogglePane()
        => IsPaneOpen = !IsPaneOpen;

    /// <summary>切换到配置页（抽屉底部固定入口）</summary>
    [RelayCommand]
    private void OpenConfig()
        => SelectedNavItem = ConfigNavItem;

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

    #endregion
}