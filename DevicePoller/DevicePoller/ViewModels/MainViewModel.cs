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
/// 页面逻辑在 MasterViewModel（主站联调）与 SlaveSimulatorViewModel（从站模拟器）
/// </summary>
public partial class MainViewModel : ViewModelBase
{
    /// <summary>工程文件路径（工作目录）</summary>
    public const string ProjectPath = "DevicePoller.project.json";

    private readonly LoggingController loggingController;

    public MainViewModel(
        MasterViewModel master,
        SlaveSimulatorViewModel simulator,
        LoggingController loggingController,
        PollerProject project)
    {
        Master = master;
        Simulator = simulator;
        this.loggingController = loggingController;
        logLevel = project.Log.MinimumLevel;

        NavItems =
        [
            new NavItemViewModel(Strings.Get("Main_TabMaster"), Master),
            new NavItemViewModel(Strings.Get("Main_TabSlave"), Simulator),
        ];
        selectedNavItem = NavItems[0];
        Master.ProjectChanged += (s, e) => SaveProject();
    }

    /// <summary>主站联调页</summary>
    public MasterViewModel Master { get; }

    /// <summary>从站模拟器页</summary>
    public SlaveSimulatorViewModel Simulator { get; }

    /// <summary>汉堡菜单导航项</summary>
    public ObservableCollection<NavItemViewModel> NavItems { get; }

    /// <summary>当前选中的导航项</summary>
    [ObservableProperty]
    private NavItemViewModel? selectedNavItem;

    /// <summary>汉堡菜单展开状态</summary>
    [ObservableProperty]
    private bool isPaneOpen = true;

    [ObservableProperty]
    private string logLevel;

    /// <summary>工程保存状态提示（状态栏）</summary>
    [ObservableProperty]
    private string projectStatusText = " ";

    /// <summary>ComboBox 选项：日志等级</summary>
    public static string[] LogLevelOptions { get; } = LoggingController.LevelOptions;

    /// <summary>应用版本（状态栏展示）</summary>
    public static string AppVersion
        => "v" + (typeof(MainViewModel).Assembly.GetName().Version?.ToString(3) ?? "-");

    partial void OnLogLevelChanged(string value)
    {
        loggingController.Apply(value);
        // 等级变更即时写回工程文件（FR-107）
        SaveProject();
    }

    /// <summary>展开/收起汉堡菜单</summary>
    [RelayCommand]
    private void TogglePane()
        => IsPaneOpen = !IsPaneOpen;

    /// <summary>保存工程（连接、轮询、日志等级）</summary>
    [RelayCommand]
    private void SaveProject()
    {
        var project = new PollerProject
        {
            Log = { MinimumLevel = LogLevel },
            Connections = Master.ExportConnections(),
        };
        PollerProjectStore.Save(project, ProjectPath);
        ProjectStatusText = Strings.Format("Main_ProjectSaved", DateTime.Now.ToString("HH:mm:ss"));
    }

    /// <summary>从工程文件加载（App 启动时调用）</summary>
    public static PollerProject LoadProjectOrDefault()
        => File.Exists(ProjectPath) ? PollerProjectStore.Load(ProjectPath) : new PollerProject();
}

