using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using DevicePoller.Services;
using DevicePoller.Localization;

namespace DevicePoller.ViewModels;

/// <summary>主界面：连接列表、从站模拟器、工程与日志管理</summary>
public partial class MainViewModel : ViewModelBase
{
    /// <summary>工程文件路径（工作目录）</summary>
    public const string ProjectPath = "DevicePoller.project.json";

    private readonly IProtocolClientFactory factory;
    private readonly LoggingController loggingController;

    public MainViewModel(IProtocolClientFactory factory, LoggingController loggingController, PollerProject project)
    {
        this.factory = factory;
        this.loggingController = loggingController;
        logLevel = project.Log.MinimumLevel;

        foreach (var config in project.Connections)
        {
            var connection = new ConnectionViewModel(factory, config.Name, config.Settings);
            if (config.Polling is not null)
            {
                connection.ApplyPollingConfig(config.Polling);
            }

            Connections.Add(connection);
        }

        if (Connections.Count == 0)
        {
            // 默认连接指向本机 1502 端口，可连内置模拟从站
            Connections.Add(new ConnectionViewModel(factory, "连接 1", new ModbusConnectionSettings()));
        }

        SelectedConnection = Connections[0];
    }

    /// <summary>全部连接会话</summary>
    public ObservableCollection<ConnectionViewModel> Connections { get; } = [];

    /// <summary>当前选中的连接</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedConnection))]
    private ConnectionViewModel? selectedConnection;

    /// <summary>是否存在选中连接（控制工作区显隐）</summary>
    public bool HasSelectedConnection => SelectedConnection is not null;

    /// <summary>从站模拟器</summary>
    public SlaveSimulatorViewModel Simulator { get; } = new();

    [ObservableProperty]
    private string logLevel;

    /// <summary>工程保存状态提示</summary>
    [ObservableProperty]
    private string projectStatusText = "工程未保存";

    /// <summary>ComboBox 选项：日志等级</summary>
    public static string[] LogLevelOptions { get; } = LoggingController.LevelOptions;

    partial void OnLogLevelChanged(string value)
        => loggingController.Apply(value);

    /// <summary>新建连接（默认参数指向本机 1502 端口）</summary>
    [RelayCommand]
    private void AddConnection()
    {
        var connection = new ConnectionViewModel(factory, $"连接 {Connections.Count + 1}", new ModbusConnectionSettings());
        Connections.Add(connection);
        SelectedConnection = connection;
    }

    /// <summary>删除指定连接并释放其资源</summary>
    [RelayCommand]
    private void RemoveConnection(ConnectionViewModel? connection)
    {
        if (connection is null)
        {
            return;
        }

        connection.Dispose();
        Connections.Remove(connection);

        if (SelectedConnection == connection)
        {
            SelectedConnection = Connections.Count > 0 ? Connections[^1] : null;
        }
    }

    /// <summary>保存工程（连接、轮询、日志等级）</summary>
    [RelayCommand]
    private void SaveProject()
    {
        var project = new PollerProject
        {
            Log = { MinimumLevel = LogLevel },
            Connections = Connections
                .Select(c => new ConnectionConfig
                {
                    Name = c.Name,
                    Settings = c.BuildSettings(),
                    Polling = c.ExportPollingConfig(),
                })
                .ToList(),
        };
        PollerProjectStore.Save(project, ProjectPath);
        ProjectStatusText = Strings.Format("Main_ProjectSaved", DateTime.Now.ToString("HH:mm:ss"));
    }

    /// <summary>从工程文件加载（App 启动时调用）</summary>
    public static PollerProject LoadProjectOrDefault()
        => File.Exists(ProjectPath) ? PollerProjectStore.Load(ProjectPath) : new PollerProject();
}

