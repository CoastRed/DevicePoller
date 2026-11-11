using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using DevicePoller.Localization;
using DevicePoller.Services;

using System;

namespace DevicePoller.ViewModels;

/// <summary>主站联调页：连接列表与选中连接的工作区</summary>
public partial class MasterViewModel : ViewModelBase
{
    private readonly IProtocolClientFactory factory;
    private readonly IDialogService dialogService;

    /// <summary>连接列表发生增删等需要持久化的变更时触发（由外壳订阅并自动保存工程）</summary>
    public event EventHandler? ProjectChanged;

    public MasterViewModel(IProtocolClientFactory factory, IDialogService dialogService, PollerProject project)
    {
        this.factory = factory;
        this.dialogService = dialogService;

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
            Connections.Add(new ConnectionViewModel(
                factory,
                Strings.Format("Main_DefaultConnectionName", 1),
                new ModbusConnectionSettings()));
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

    /// <summary>新建连接（默认参数指向本机 1502 端口）</summary>
    [RelayCommand]
    private async Task AddConnectionAsync()
    {
        var defaultName = Strings.Format("Main_DefaultConnectionName", Connections.Count + 1);
        var result = await dialogService.ShowConnectionDialogAsync(new ConnectionDialogViewModel(defaultName));
        if (result is null)
        {
            return;
        }

        var connection = new ConnectionViewModel(factory, result.Name, result.Settings);
        Connections.Add(connection);
        SelectedConnection = connection;
        OnProjectChanged();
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
        OnProjectChanged();

        if (SelectedConnection == connection)
        {
            SelectedConnection = Connections.Count > 0 ? Connections[^1] : null;
        }
    }

    private void OnProjectChanged()
        => ProjectChanged?.Invoke(this, EventArgs.Empty);

    /// <summary>导出全部连接配置（工程保存入口）</summary>
    public List<ConnectionConfig> ExportConnections()
        => Connections
            .Select(c => new ConnectionConfig
            {
                Name = c.Name,
                Settings = c.BuildSettings(),
                Polling = c.ExportPollingConfig(),
            })
            .ToList();
}



