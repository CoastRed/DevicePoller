using System.Collections.ObjectModel;
using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Modbus;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace DevicePoller.ViewModels;

/// <summary>主界面：连接列表与选中连接的工作区</summary>
public partial class MainViewModel : ViewModelBase
{
    private readonly IProtocolClientFactory factory;

    public MainViewModel(IProtocolClientFactory factory)
    {
        this.factory = factory;
        // 首个默认连接：可直接连接内置模拟从站（127.0.0.1:1502）
        Connections.Add(new ConnectionViewModel(factory, "连接 1", new ModbusConnectionSettings()));
    }

    /// <summary>全部连接会话</summary>
    public ObservableCollection<ConnectionViewModel> Connections { get; } = [];

    /// <summary>当前选中的连接</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedConnection))]
    private ConnectionViewModel? selectedConnection;

    /// <summary>是否存在选中连接（控制工作区显隐）</summary>
    public bool HasSelectedConnection => SelectedConnection is not null;

    partial void OnSelectedConnectionChanged(ConnectionViewModel? value)
    {
        foreach (var connection in Connections)
        {
            connection.IsSelected = ReferenceEquals(connection, value);
        }
    }

    /// <summary>新建连接（默认参数指向本机 1502 端口，可连内置模拟从站）</summary>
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
}

