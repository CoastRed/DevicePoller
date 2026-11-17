using System.Collections.ObjectModel;
using System.IO;
using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Configuration;
using DevicePoller.Services;
using DevicePoller.Localization;

namespace DevicePoller.ViewModels;

/// <summary>
/// 应用外壳：汉堡菜单导航 + 底部状态栏
/// 页面逻辑在 PlcClientViewModel（PLC客户端管理）与 PlcSimulatorViewModel（PLC模拟器）
/// </summary>
public partial class MainViewModel : ViewModelBase
{
    #region 字段与构造

    /// <summary>工程文件路径（工作目录）</summary>
    public const string ProjectPath = "DevicePoller.project.json";

    private readonly LoggingController _loggingController;

    public MainViewModel(
        PlcClientViewModel client,
        PlcSimulatorViewModel simulator,
        PlcMonitorViewModel monitor,
        LoggingController loggingController,
        PollerProject project)
    {
        Client = client;
        Simulator = simulator;
        Monitor = monitor;
        _loggingController = loggingController;
        LogLevel = project.Log.MinimumLevel;

        NavItems =
        [
            new NavItemViewModel(Strings.Get("Main_TabClient"), Strings.Get("Main_ClientDescription"), Client),
            new NavItemViewModel(Strings.Get("Main_TabMonitor"), Strings.Get("Main_MonitorDescription"), Monitor),
            new NavItemViewModel(Strings.Get("Main_TabSimulator"), Strings.Get("Main_SimulatorDescription"), Simulator),
        ];
        SelectedNavItem = NavItems[0];
        Client.ProjectChanged += (s, e) => SaveProject();
        Monitor.ProjectChanged += (s, e) => SaveProject();
    }

    #endregion

    #region 页面与导航

    /// <summary>PLC客户端管理页</summary>
    public PlcClientViewModel Client { get; }

    /// <summary>PLC模拟器页</summary>
    public PlcSimulatorViewModel Simulator { get; }

    /// <summary>PLC点位监控页</summary>
    public PlcMonitorViewModel Monitor { get; }

    /// <summary>汉堡菜单导航项</summary>
    public ObservableCollection<NavItemViewModel> NavItems { get; }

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

    #region 可观察属性

    [ObservableProperty]
    public partial string LogLevel { get; set; }

    /// <summary>工程保存状态提示（状态栏）</summary>
    [ObservableProperty]
    public partial string ProjectStatusText { get; set; } = " ";

    /// <summary>ComboBox 选项：日志等级</summary>
    public static string[] LogLevelOptions { get; } = LoggingController.LevelOptions;

    /// <summary>应用版本（状态栏展示）</summary>
    public static string AppVersion
        => "v" + (typeof(MainViewModel).Assembly.GetName().Version?.ToString(3) ?? "-");

    partial void OnLogLevelChanged(string value)
    {
        _loggingController.Apply(value);
        // 等级变更即时写回工程文件（FR-107）
        SaveProject();
    }

    #endregion

    #region 命令

    /// <summary>展开/收起汉堡菜单</summary>
    [RelayCommand]
    private void TogglePane()
        => IsPaneOpen = !IsPaneOpen;

    /// <summary>保存工程（连接、轮询、监控点位、日志等级）</summary>
    [RelayCommand]
    private void SaveProject()
    {
        var project = new PollerProject
        {
            Log = { MinimumLevel = LogLevel },
            Connections = Client.ExportConnections(),
            MonitorGroups = Monitor.ExportMonitorGroups(),
        };
        PollerProjectStore.Save(project, ProjectPath);
        ProjectStatusText = Strings.Format("Main_ProjectSaved", DateTime.Now.ToString("HH:mm:ss"));
    }

    #endregion

    #region 私有方法

    /// <summary>从工程文件加载（App 启动时调用）</summary>
    public static PollerProject LoadProjectOrDefault()
        => File.Exists(ProjectPath) ? PollerProjectStore.Load(ProjectPath) : new PollerProject();

    #endregion
}
