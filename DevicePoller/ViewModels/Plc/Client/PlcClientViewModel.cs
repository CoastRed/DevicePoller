using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Logging;
using DevicePoller.Core.Modbus;
using DevicePoller.Core.Polling;
using DevicePoller.Localization;
using DevicePoller.Services;
using System.Collections.ObjectModel;
using DevicePoller.ViewModels.Base;
using DevicePoller.ViewModels.Dialogs;

namespace DevicePoller.ViewModels.Plc;

/// <summary>连接改名事件参数：监控分组、点位行与写入脚本步骤均按连接名定位，改名后需同步</summary>
public sealed class ConnectionRenamedEventArgs(string oldName, string newName) : EventArgs
{
    /// <summary>改名前的连接名</summary>
    public string OldName { get; } = oldName;

    /// <summary>改名后的连接名</summary>
    public string NewName { get; } = newName;
}

/// <summary>PLC客户端管理页：连接列表与选中连接的工作区</summary>
public partial class PlcClientViewModel : LocalizationAwareViewModelBase
{
    #region 字段与构造

    private readonly IProtocolClientFactory _factory;
    private readonly IDialogService _dialogService;
    private readonly CommunicationTraceHub? _traceHub;

    /// <summary>连接列表发生增删等需要持久化的变更时触发（由外壳订阅并自动保存工程）</summary>
    public event EventHandler? ProjectChanged;

    /// <summary>删除连接前查询其监控点位数的提供器（由外壳注入，确认文案据此提示级联范围）；未注入视为无点位</summary>
    public Func<ConnectionViewModel, int>? DependentPointCountProvider { get; set; }

    /// <summary>把点位并入监控页（由监控页注入，供连接页的扫描结果使用）</summary>
    public Func<IReadOnlyList<ImportedPoint>, (int Added, int Skipped)>? MonitorPointImporter { get; set; }

    /// <summary>连接改名（编辑连接后名称变化）时触发，监控页据此同步分组、点位行与写入脚本步骤的连接名</summary>
    public event EventHandler<ConnectionRenamedEventArgs>? ConnectionRenamed;

    public PlcClientViewModel(IProtocolClientFactory factory, IDialogService dialogService, PollerProject project, CommunicationTraceHub? traceHub = null)
    {
        _traceHub = traceHub;
        _factory = factory;
        _dialogService = dialogService;

        foreach (var config in project.Connections)
        {
            var connection = new ConnectionViewModel(factory, config.Name, config.Settings, config.Group)
            {
                TraceHub = traceHub,
                DialogService = dialogService,
                IsReadOnly = config.IsReadOnly,
                MergeReads = config.MergeReads,
                MergeGap = config.MergeGap,
            };
            if (config.Polling is not null)
            {
                connection.ApplyPollingConfig(config.Polling);
            }

            AddTrackedConnection(connection);
        }

        if (Connections.Count == 0)
        {
            // 默认连接指向本机 1502 端口，可连内置模拟从站
            AddTrackedConnection(new ConnectionViewModel(
                factory,
                LangStrings.Format("Main_DefaultConnectionName", 1),
                new ModbusConnectionSettings(),
                string.Empty)
            {
                TraceHub = traceHub,
                DialogService = dialogService,
            });
        }

        SelectedConnection = Connections[0];
        RefreshGroupFilters();
    }

    #endregion

    #region 连接与分组筛选（可观察属性）

    /// <summary>全部连接会话</summary>
    public ObservableCollection<ConnectionViewModel> Connections { get; } = [];

    /// <summary>分组筛选项（由全部连接的分组名聚合）</summary>
    public ObservableCollection<GroupFilterItem> GroupFilters { get; } = [];

    /// <summary>按勾选分组过滤后的连接列表（未勾选时显示全部）</summary>
    public ObservableCollection<ConnectionViewModel> FilteredConnections { get; } = [];

    /// <summary>连接列表搜索关键字</summary>
    [ObservableProperty]
    public partial string ConnectionSearchText { get; set; } = string.Empty;

    partial void OnConnectionSearchTextChanged(string value)
        => RefreshFilteredConnections();

    /// <summary>连接列表数量摘要</summary>
    public string ConnectionCountText
        => LangStrings.Format("Main_ConnectionCount", Connections.Count);

    /// <summary>筛选按钮摘要文案（未勾选显示全部分组，勾选显示分组名列表）</summary>
    public string GroupFilterSummary
    {
        get
        {
            var selected = GroupFilters.Where(g => g.IsChecked).Select(g => g.Name).ToList();
            return selected.Count == 0 ? LangStrings.Get("Main_GroupAll") : string.Join(", ", selected);
        }
    }

    /// <summary>当前选中的连接</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedConnection))]
    public partial ConnectionViewModel? SelectedConnection { get; set; }

    /// <summary>是否存在选中连接（控制工作区显隐）</summary>
    public bool HasSelectedConnection => SelectedConnection is not null;

    #endregion

    #region 命令

    /// <summary>新建连接（默认参数指向本机 1502 端口）</summary>
    [RelayCommand]
    private async Task AddConnectionAsync()
    {
        var defaultName = LangStrings.Format("Main_DefaultConnectionName", Connections.Count + 1);
        var dialog = new ConnectionDialogViewModel(defaultName, GetExistingGroups());
        var result = await _dialogService.ShowConnectionDialogAsync(dialog);
        if (result is null)
        {
            return;
        }

        var connection = new ConnectionViewModel(_factory, result.Name, result.Settings, result.Group)
        {
            TraceHub = _traceHub,
            DialogService = _dialogService,
            IsReadOnly = result.IsReadOnly,
            MergeReads = result.MergeReads,
            MergeGap = result.MergeGap,
        };
        AddTrackedConnection(connection);
        RefreshGroupFilters();
        SelectedConnection = connection;
        OnProjectChanged();
    }

    /// <summary>编辑连接参数（修改后断开原连接，需重新连接生效）</summary>
    [RelayCommand]
    private async Task EditConnectionAsync(ConnectionViewModel? connection)
    {
        if (connection is null)
        {
            return;
        }

        var dialog = new ConnectionDialogViewModel(connection.Name, connection.BuildSettings(), connection.Group, GetExistingGroups())
        {
            IsReadOnly = connection.IsReadOnly,
            MergeReads = connection.MergeReads,
            MergeGap = connection.MergeGap.ToString(),
        };
        var result = await _dialogService.ShowConnectionDialogAsync(dialog);
        if (result is null)
        {
            return;
        }

        var oldName = connection.Name;
        await connection.ApplyConnectionSettingsAsync(result.Name, result.Group, result.Settings, result.IsReadOnly, new PollReadOptions(result.MergeReads, result.MergeGap));
        if (!string.Equals(oldName, connection.Name, StringComparison.Ordinal))
        {
            ConnectionRenamed?.Invoke(this, new ConnectionRenamedEventArgs(oldName, connection.Name));
        }

        RefreshGroupFilters();
        OnProjectChanged();
    }

    /// <summary>确认后删除指定连接并释放其资源；其监控分组与点位由监控页级联移除</summary>
    [RelayCommand]
    private async Task RemoveConnectionAsync(ConnectionViewModel? connection)
    {
        if (connection is null)
        {
            return;
        }

        var pointCount = DependentPointCountProvider?.Invoke(connection) ?? 0;
        var message = pointCount > 0
            ? LangStrings.Format("Conn_DeleteMessageWithPoints", connection.Name, pointCount)
            : LangStrings.Format("Conn_DeleteMessage", connection.Name);
        if (!await _dialogService.ShowConfirmAsync(LangStrings.Get("Conn_DeleteTitle"), message))
        {
            return;
        }

        connection.Dispose();
        Connections.Remove(connection);
        RefreshGroupFilters();
        OnProjectChanged();

        if (SelectedConnection == connection)
        {
            SelectedConnection = Connections.Count > 0 ? Connections[^1] : null;
        }
    }

    /// <summary>一键连接筛选结果中的全部未连接 PLC（串行连接，避免共用串口的 RTU 设备冲突）</summary>
    [RelayCommand]
    private async Task ConnectAllAsync()
    {
        foreach (var connection in FilteredConnections.ToList())
        {
            if (!connection.IsConnected)
            {
                await connection.ConnectAsync();
            }
        }
    }

    /// <summary>一键断开全部已连接 PLC（不受筛选影响）</summary>
    [RelayCommand]
    private async Task DisconnectAllAsync()
    {
        foreach (var connection in Connections.ToList())
        {
            if (connection.IsConnected)
            {
                await connection.DisconnectAsync();
            }
        }
    }

    #endregion

    #region 私有方法

    private void OnProjectChanged()
        => ProjectChanged?.Invoke(this, EventArgs.Empty);

    // 订阅须在恢复轮询配置之后，避免加载过程触发保存
    private void AddTrackedConnection(ConnectionViewModel connection)
    {
        connection.ConfigChanged += (_, _) => OnProjectChanged();
        connection.AddMonitorPoints = points => MonitorPointImporter?.Invoke(
            points.Select(point => new ImportedPoint(connection.Name, point)).ToList()) ?? (0, points.Count);
        Connections.Add(connection);
    }

    /// <summary>语言热切换后刷新未分组筛选名与计算文案</summary>
    protected override void OnCultureChangedCore()
    {
        foreach (var group in GroupFilters)
        {
            group.RefreshLocalization();
        }

        RefreshFilteredConnections();
    }

    /// <summary>重建分组筛选项并保持勾选状态，随后刷新过滤结果</summary>
    private void RefreshGroupFilters()
    {
        var checkedNames = GroupFilters.Where(g => g.IsChecked).Select(g => g.Name).ToHashSet();
        GroupFilters.Clear();
        foreach (var (name, isUngrouped) in EnumerateGroupNames())
        {
            var item = new GroupFilterItem(name, isUngrouped) { IsChecked = checkedNames.Contains(name) };
            item.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(GroupFilterItem.IsChecked))
                {
                    RefreshFilteredConnections();
                }
            };
            GroupFilters.Add(item);
        }

        RefreshFilteredConnections();
    }

    /// <summary>按勾选分组刷新过滤列表（未勾选任何分组时显示全部）</summary>
    private void RefreshFilteredConnections()
    {
        var selected = GroupFilters.Where(g => g.IsChecked).Select(g => (g.IsUngrouped, g.Name)).ToHashSet();
        var showAll = selected.Count == 0;
        var keyword = ConnectionSearchText.Trim();

        FilteredConnections.Clear();
        foreach (var connection in Connections)
        {
            var matchesGroup = showAll || selected.Contains(ResolveGroupKey(connection));
            var matchesKeyword = keyword.Length == 0
                || connection.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                || connection.GroupDisplay.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                || string.Equals(connection.Host, keyword, StringComparison.OrdinalIgnoreCase)
                || string.Equals(connection.PortName, keyword, StringComparison.OrdinalIgnoreCase);

            if (matchesGroup && matchesKeyword)
            {
                FilteredConnections.Add(connection);
            }
        }

        OnPropertyChanged(nameof(GroupFilterSummary));
        OnPropertyChanged(nameof(ConnectionCountText));
    }

    /// <summary>聚合全部连接的分组筛选项（未分组桶排最后）</summary>
    private IEnumerable<(string Name, bool IsUngrouped)> EnumerateGroupNames()
    {
        var items = new List<(string Name, bool IsUngrouped)>();
        var hasUngrouped = false;
        foreach (var connection in Connections)
        {
            if (string.IsNullOrWhiteSpace(connection.Group))
            {
                hasUngrouped = true;
            }
            else
            {
                var name = connection.Group.Trim();
                if (!items.Any(i => !i.IsUngrouped && i.Name == name))
                {
                    items.Add((name, false));
                }
            }
        }

        if (hasUngrouped)
        {
            items.Add((LangStrings.Get("Group_Ungrouped"), true));
        }

        return items;
    }

    /// <summary>连接的分组筛选键（IsUngrouped 标志区分真实分组与未分组桶）</summary>
    private static (bool IsUngrouped, string Name) ResolveGroupKey(ConnectionViewModel connection)
        => string.IsNullOrWhiteSpace(connection.Group)
            ? (true, LangStrings.Get("Group_Ungrouped"))
            : (false, connection.Group.Trim());

    /// <summary>现有分组名列表（不含未分组，供对话框下拉选择）</summary>
    private List<string> GetExistingGroups()
    {
        var groups = new List<string>();
        foreach (var connection in Connections)
        {
            var group = connection.Group?.Trim();
            if (!string.IsNullOrEmpty(group) && !groups.Contains(group, StringComparer.Ordinal))
            {
                groups.Add(group);
            }
        }

        return groups;
    }

    /// <summary>导出全部连接配置（工程保存入口）</summary>
    public List<ConnectionConfig> ExportConnections()
        => Connections
            .Select(c => new ConnectionConfig
            {
                Name = c.Name,
                Group = c.Group?.Trim() ?? string.Empty,
                Settings = c.BuildSettings(),
                Polling = c.ExportPollingConfig(),
                IsReadOnly = c.IsReadOnly,
                MergeReads = c.MergeReads,
                MergeGap = c.MergeGap,
            })
            .ToList();

    #endregion
}
