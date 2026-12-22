using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Client;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using DevicePoller.Localization;
using DevicePoller.Services;
using System.Collections.Specialized;
using System.Collections.ObjectModel;
using System.Globalization;
using DevicePoller.Models;
using DevicePoller.ViewModels.Base;

namespace DevicePoller.ViewModels.Plc;

/// <summary>监控分组运行状态</summary>
public enum MonitorGroupStatus
{
    /// <summary>未启动</summary>
    Stopped,

    /// <summary>连接中</summary>
    Connecting,

    /// <summary>监控中</summary>
    Running,

    /// <summary>启动失败或连接不存在</summary>
    Failed,
}

/// <summary>标签筛选项：标签名与勾选状态（多选过滤）</summary>
public sealed partial class TagFilterItem : ViewModelBase
{
    /// <summary>标签名</summary>
    public string Name { get; }

    /// <summary>是否勾选（勾选即纳入筛选结果）</summary>
    [ObservableProperty]
    public partial bool IsChecked { get; set; }

    public TagFilterItem(string name)
    {
        Name = name;
    }
}

/// <summary>监控点位行：点位定义、标签、实时值与行内写入同表展示</summary>
public sealed partial class MonitorPointRow : ViewModelBase
{
    private readonly List<string> _userTags = [];
    private bool _isNormalizingTags;

    /// <summary>所属连接名（作为首个标签展示，不可删除）；连接改名后由分组同步</summary>
    public string OwnerConnectionName { get; private set; }

    /// <summary>点位名称（行内可编辑，可为空）</summary>
    [ObservableProperty]
    public partial string Name { get; set; }

    /// <summary>从站号（点位属性，添加时确定）</summary>
    public byte SlaveId { get; }

    /// <summary>读取功能码（决定监控区与写入区）</summary>
    public ModbusFunctionCode FunctionCode { get; }

    /// <summary>点位地址（0 基）</summary>
    public ushort Address { get; }

    /// <summary>解码数据类型</summary>
    public RegisterDataType DataType { get; }

    /// <summary>区类型显示名（随语言热切换刷新）</summary>
    [ObservableProperty]
    public partial string AreaDisplay { get; set; } = string.Empty;

    /// <summary>数据类型简称（构造时固定，如 short/int）</summary>
    public string TypeDisplay { get; }

    /// <summary>行内写入命令（由所属分组注入，寄存器区使用）</summary>
    public IAsyncRelayCommand<MonitorPointRow?>? WriteCommand { get; set; }

    /// <summary>线圈行快捷写 True 命令（由所属分组注入）</summary>
    public IAsyncRelayCommand<MonitorPointRow?>? WriteCoilTrueCommand { get; set; }

    /// <summary>线圈行快捷写 False 命令（由所属分组注入）</summary>
    public IAsyncRelayCommand<MonitorPointRow?>? WriteCoilFalseCommand { get; set; }

    /// <summary>寄存器行快捷写 1 命令（由所属分组注入）</summary>
    public IAsyncRelayCommand<MonitorPointRow?>? WriteRegisterOneCommand { get; set; }

    /// <summary>寄存器行快捷写 0 命令（由所属分组注入）</summary>
    public IAsyncRelayCommand<MonitorPointRow?>? WriteRegisterZeroCommand { get; set; }

    /// <summary>是否为可写线圈行（显示 True/False 快捷写入）</summary>
    public bool IsCoilWritable => FunctionCode == ModbusFunctionCode.ReadCoils;

    /// <summary>是否为可写寄存器行（保持寄存器区，显示写值输入）</summary>
    public bool IsRegisterWritable => FunctionCode == ModbusFunctionCode.ReadHoldingRegisters;

    /// <summary>行内读取一次命令（由所属分组注入）</summary>
    public IAsyncRelayCommand<MonitorPointRow?>? ReadOnceCommand { get; set; }

    /// <summary>行内删除命令（由所属分组注入）</summary>
    public IRelayCommand<MonitorPointRow?>? DeleteCommand { get; set; }

    /// <summary>带确认的删除命令（由所属分组注入，移动端详情页使用；桌面按钮仍绑 DeleteCommand 直接删除）</summary>
    public IAsyncRelayCommand<MonitorPointRow?>? RequestDeleteCommand { get; set; }

    /// <summary>所属分组（创建时注入；移动端详情页据此判断运行状态）</summary>
    public MonitorGroupViewModel? Owner { get; internal set; }

    /// <summary>标签变更后请求保存工程（由所属分组注入）</summary>
    public Action? SaveRequested { get; set; }

    /// <summary>监控值（未读取时为空；读取失败显示失败文案）</summary>
    [ObservableProperty]
    public partial string Value { get; set; } = string.Empty;

    /// <summary>最近一轮读取是否失败（切换值列正常值/失败文案）</summary>
    [ObservableProperty]
    public partial bool IsValueFailed { get; set; }

    /// <summary>行内写入值输入（单值）</summary>
    [ObservableProperty]
    public partial string WriteValue { get; set; } = "0";

/// <summary>标签文本（逗号分隔；首个为连接名标签，编辑时自动保留）</summary>
    [ObservableProperty]
    public partial string TagsText { get; set; } = string.Empty;

    public MonitorPointRow(
        string ownerConnectionName,
        byte slaveId,
        string name,
        ModbusFunctionCode functionCode,
        ushort address,
        RegisterDataType dataType,
        IEnumerable<string>? userTags = null)
    {
        OwnerConnectionName = ownerConnectionName;
        SlaveId = slaveId;
        Name = name;
        FunctionCode = functionCode;
        Address = address;
        DataType = dataType;
        RefreshLocalization();
        TypeDisplay = RegisterDataTypeInfo.ShortName(dataType);
        if (userTags is not null)
        {
            _userTags.AddRange(userTags
                .Where(t => !string.IsNullOrWhiteSpace(t) && t != ownerConnectionName)
                .Distinct());
        }

        TagsText = FormatTags();
    }

    /// <summary>用户标签快照（不含连接名标签，供工程导出）</summary>
    public IReadOnlyList<string> UserTags
        => _userTags.ToArray();

    /// <summary>所属连接改名后同步归属名</summary>
    internal void RenameOwner(string connectionName) => OwnerConnectionName = connectionName;

    /// <summary>应用成功读取结果（UI 线程调用）</summary>
    public void Update(string value)
    {
        Value = value;
        IsValueFailed = false;
    }

    /// <summary>标记本轮读取失败（UI 线程调用）</summary>
    public void MarkReadFailed()
    {
        Value = LangStrings.Get("Mon_ReadFailed");
        IsValueFailed = true;
    }

    /// <summary>语言热切换后刷新区名与读取失败文案</summary>
    public void RefreshLocalization()
    {
        AreaDisplay = PollPointRow.GetAreaDisplay(FunctionCode);
        if (IsValueFailed)
        {
            Value = LangStrings.Get("Mon_ReadFailed");
        }
    }

    /// <summary>名称修改后请求保存工程（由所属分组注入）</summary>
    partial void OnNameChanged(string value)
        => SaveRequested?.Invoke();

    partial void OnTagsTextChanged(string value)
    {
        if (_isNormalizingTags)
        {
            return;
        }

        // 连接归属由分组展示，文本中剔除同名输入，只保留用户标签
        _userTags.Clear();
        _userTags.AddRange(value
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(t => t != OwnerConnectionName)
            .Distinct());
        var formatted = FormatTags();
        if (formatted != value)
        {
            _isNormalizingTags = true;
            TagsText = formatted;
            _isNormalizingTags = false;
        }

        SaveRequested?.Invoke();
    }

    private string FormatTags()
        => string.Join(",", _userTags);
}


/// <summary>监控分组：绑定一个已保存连接的点位集合与独立轮询循环</summary>
public sealed partial class MonitorGroupViewModel : LocalizationAwareViewModelBase
{
    #region 字段与构造

    private readonly IProtocolClientFactory _factory;
    private readonly Action _onChanged;
    private readonly Func<ModbusConnectionSettings?>? _temporaryConnectionSettingsProvider;
    private readonly object _pointsGate = new();

    private IProtocolClient? _client;
    private CancellationTokenSource? _pollingCancellation;
    private Task? _pollingLoop;

    public MonitorGroupViewModel(
        IProtocolClientFactory factory,
        string connectionName,
        Action onChanged,
        Func<ModbusConnectionSettings?>? temporaryConnectionSettingsProvider = null)
    {
        _factory = factory;
        ConnectionName = connectionName;
        _onChanged = onChanged;
        _temporaryConnectionSettingsProvider = temporaryConnectionSettingsProvider;
    }

    #endregion

    #region 可观察属性

    /// <summary>绑定的连接名；连接改名后经 Rename 同步，监控与写入脚本均按此名定位点位</summary>
    public string ConnectionName { get; private set; }

    /// <summary>按连接名解析临时读写参数的解析器；连接改名后以分组当前名查找，优先于构造时注入的提供器</summary>
    internal Func<string, ModbusConnectionSettings?>? ConnectionSettingsResolver { get; set; }

    /// <summary>所属页面（创建分组时注入；移动端分组页经它取连接列表与进入新增点位表单）</summary>
    public PlcMonitorViewModel? Page { get; internal set; }

    /// <summary>带确认的点位删除命令（由页面注入到各行，移动端详情页使用）</summary>
    internal IAsyncRelayCommand<MonitorPointRow?>? RequestDeletePointCommand { get; set; }

    /// <summary>监控点位列表（全部点位，监控与轮询始终作用于它）</summary>
    public ObservableCollection<MonitorPointRow> Points { get; } = [];

    /// <summary>点位名称过滤后的展示列表（表格仅绑定它，监控与轮询不受影响）</summary>
    public ObservableCollection<MonitorPointRow> VisiblePoints { get; } = [];

    private string _pointNameFilter = string.Empty;

    /// <summary>设置点位名称过滤关键字（空表示全部显示）</summary>
    public void SetPointNameFilter(string keyword)
    {
        _pointNameFilter = keyword?.Trim() ?? string.Empty;
        RebuildVisiblePoints();
    }

    private void RebuildVisiblePoints()
    {
        lock (_pointsGate)
        {
            VisiblePoints.Clear();
            foreach (var row in Points.Where(p => _pointNameFilter.Length == 0
                || p.Name.Contains(_pointNameFilter, StringComparison.OrdinalIgnoreCase)))
            {
                VisiblePoints.Add(row);
            }
        }
    }

    /// <summary>是否监控中</summary>
    [ObservableProperty]
    public partial bool IsRunning { get; set; }

    /// <summary>分组状态（驱动状态颜色）</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusBrush))]
    public partial MonitorGroupStatus Status { get; set; } = MonitorGroupStatus.Stopped;

    /// <summary>最近一次写入结果（显示在分组头最右侧）</summary>
    [ObservableProperty]
    public partial string LastWriteStatusText { get; set; } = " ";

    /// <summary>分组状态文案</summary>
    [ObservableProperty]
    public partial string StatusText { get; set; } = LangStrings.Get("Mon_GroupStopped");

    /// <summary>所属连接改名后同步分组名与点位归属名（监控与写入脚本按连接名定位点位）</summary>
    internal void Rename(string connectionName)
    {
        if (ConnectionName == connectionName)
        {
            return;
        }

        ConnectionName = connectionName;
        OnPropertyChanged(nameof(ConnectionName));
        foreach (var point in Points)
        {
            point.RenameOwner(connectionName);
        }
    }

    /// <summary>语言热切换后刷新点位行与已知状态文案</summary>
    internal void RefreshLocalization()
    {
        foreach (var point in Points)
        {
            point.RefreshLocalization();
        }

        StatusText = Status switch
        {
            MonitorGroupStatus.Connecting => LangStrings.Get("Status_Connecting"),
            MonitorGroupStatus.Running => LangStrings.Get("Mon_GroupRunning"),
            MonitorGroupStatus.Stopped => LangStrings.Get("Mon_GroupStopped"),
            _ => StatusText,
        };
    }

    protected override void OnCultureChangedCore() => RefreshLocalization();

    /// <summary>状态颜色（绿=监控中，红=失败，灰=其他）</summary>
    public IBrush StatusBrush => Status switch
    {
        MonitorGroupStatus.Running => Brushes.Green,
        MonitorGroupStatus.Failed => Brushes.Red,
        _ => Brushes.Gray,
    };

    #endregion

    #region 命令

    /// <summary>未启动监控时临时连接读取单点一次；监控中由界面禁用并阻止执行</summary>
    [RelayCommand(CanExecute = nameof(CanReadPointOnce))]
    private async Task ReadPointOnceAsync(MonitorPointRow? row)
    {
        if (row is null || IsRunning)
        {
            return;
        }

        var settings = ConnectionSettingsResolver?.Invoke(ConnectionName) ?? _temporaryConnectionSettingsProvider?.Invoke();
        if (settings is null)
        {
            row.MarkReadFailed();
            return;
        }

        var temporaryClient = _factory.Create(settings, ConnectionName);
        try
        {
            await temporaryClient.ConnectAsync();
            var result = await ReadPollPointAsync(temporaryClient, row.SlaveId, row);
            row.Update(result.Value);
        }
        catch (Exception ex)
        {
            Serilog.Log.ForContext<MonitorGroupViewModel>().Warning(ex, "单点读取失败 连接={Connection} 从站={SlaveId} 地址={Address}", ConnectionName, row.SlaveId, row.Address);
            row.MarkReadFailed();
        }
        finally
        {
            try
            {
                await temporaryClient.DisconnectAsync();
            }
            catch
            {
                // 临时连接关闭失败时仍确保释放客户端
            }

            temporaryClient.Dispose();
        }
    }

    private bool CanReadPointOnce(MonitorPointRow? row)
        => row is not null && !IsRunning;

    /// <summary>删除行内点位（监控中由轮询快照互斥保护）</summary>
    [RelayCommand]
    private void DeletePoint(MonitorPointRow? row)
    {
        if (row is null)
        {
            return;
        }

        lock (_pointsGate)
        {
            Points.Remove(row);
        }

        if (Points.Count == 0)
        {
            // 最后一个点位被删除：停止轮询并断开连接，空分组由页面移出筛选区
            StopPollingCore();
            DisposeClientCore();
            IsRunning = false;
        }

        RebuildVisiblePoints();
        _onChanged();
    }

    /// <summary>清空分组全部点位（移动端"删除连接下全部点位"入口）：停止轮询与断开同最后一个点位删除，只触发一次保存</summary>
    public void ClearPoints()
    {
        if (Points.Count == 0)
        {
            return;
        }

        lock (_pointsGate)
        {
            Points.Clear();
        }

        StopPollingCore();
        DisposeClientCore();
        IsRunning = false;
        RebuildVisiblePoints();
        _onChanged();
    }

    /// <summary>线圈行快捷写入 True</summary>
    [RelayCommand]
    private async Task WriteCoilTrueAsync(MonitorPointRow? row)
    {
        if (row is not null)
        {
            await WritePointCoreAsync(row, true);
        }
    }

    /// <summary>线圈行快捷写入 False</summary>
    [RelayCommand]
    private async Task WriteCoilFalseAsync(MonitorPointRow? row)
    {
        if (row is not null)
        {
            await WritePointCoreAsync(row, false);
        }
    }

    /// <summary>寄存器行按写入值输入单值下发</summary>
    [RelayCommand]
    private async Task WritePointAsync(MonitorPointRow? row)
    {
        if (row is not null)
        {
            await WritePointCoreAsync(row, null);
        }
    }

    /// <summary>寄存器行快捷写 1</summary>
    [RelayCommand]
    private async Task WriteRegisterOneAsync(MonitorPointRow? row)
    {
        if (row is not null)
        {
            await WritePointCoreAsync(row, null, 1);
        }
    }

    /// <summary>寄存器行快捷写 0</summary>
    [RelayCommand]
    private async Task WriteRegisterZeroAsync(MonitorPointRow? row)
    {
        if (row is not null)
        {
            await WritePointCoreAsync(row, null, 0);
        }
    }

    // 写入核心：监控中复用已有连接；未监控时用当前连接参数临时连接并在操作后关闭；返回是否写入成功
    internal async Task<bool> WritePointCoreAsync(MonitorPointRow row, bool? coilState, ushort? fixedRegisterValue = null, string? valueTextOverride = null)
    {
        if (_client is not null && IsRunning)
        {
            return await WritePointCoreWithClientAsync(row, coilState, fixedRegisterValue, _client, valueTextOverride);
        }

        var settings = ConnectionSettingsResolver?.Invoke(ConnectionName) ?? _temporaryConnectionSettingsProvider?.Invoke();
        if (settings is null)
        {
            SetWriteStatus(row, LangStrings.Get("Mon_WriteNotConnected"));
            return false;
        }

        var temporaryClient = _factory.Create(settings, ConnectionName);
        try
        {
            await temporaryClient.ConnectAsync();
            return await WritePointCoreWithClientAsync(row, coilState, fixedRegisterValue, temporaryClient, valueTextOverride);
        }
        catch (Exception ex)
        {
            Serilog.Log.ForContext<MonitorGroupViewModel>().Warning(ex, "临时连接失败 连接={Connection}", ConnectionName);
            SetWriteStatus(row, LangStrings.Format("Status_ConnectFailed", ex.Message));
            return false;
        }
        finally
        {
            try
            {
                await temporaryClient.DisconnectAsync();
            }
            catch
            {
                // 临时连接关闭失败时仍确保释放客户端
            }

            temporaryClient.Dispose();
        }
    }

    // 执行单点下发：coilState 非空走线圈写，固定寄存器值优先，其次脚本覆盖值，否则按行内输入走寄存器写
    private async Task<bool> WritePointCoreWithClientAsync(
        MonitorPointRow row,
        bool? coilState,
        ushort? fixedRegisterValue,
        IProtocolClient client,
        string? valueTextOverride = null)
    {
        var writeValueText = coilState switch
        {
            true => "True",
            false => "False",
            _ => fixedRegisterValue?.ToString(CultureInfo.InvariantCulture)
                ?? valueTextOverride
                ?? row.WriteValue.Trim(),
        };

        try
        {
            if (coilState is bool state)
            {
                await client.WriteSingleCoilAsync(row.SlaveId, row.Address, state);
            }
            else
            {
                if (!RegisterPanelParse.TryParseValues(writeValueText, row.DataType, out var values) || values.Length != 1)
                {
                    SetWriteStatus(row, LangStrings.Format("Status_WriteValueInvalid", writeValueText));
                    return false;
                }

                writeValueText = Convert.ToString(values.GetValue(0), CultureInfo.InvariantCulture) ?? writeValueText;
                await client.WriteRegistersAsync(row.SlaveId, row.Address, values, row.DataType);
            }

            SetWriteStatus(row, LangStrings.Format("Status_WriteValueSuccess", writeValueText));
            return true;
        }
        catch (Exception ex)
        {
            Serilog.Log.ForContext<MonitorGroupViewModel>().Warning(ex, "写值失败 连接={Connection} 从站={SlaveId} 地址={Address} 值={Value}", ConnectionName, row.SlaveId, row.Address, writeValueText);
            SetWriteStatus(row, LangStrings.Format("Status_WriteValueFailed", writeValueText, ex.Message));
            return false;
        }
    }

    #endregion

    #region 启停与轮询循环

    // 将单点写入结果上移到分组头；名称为空时用地址定位点位
    private void SetWriteStatus(MonitorPointRow row, string status)
        => LastWriteStatusText = LangStrings.Format("Status_WritePointResult", GetPointDisplayName(row), status);

    private static string GetPointDisplayName(MonitorPointRow row)
        => string.IsNullOrWhiteSpace(row.Name)
            ? row.Address.ToString(CultureInfo.InvariantCulture)
            : row.Name;

    /// <summary>启动监控：连接成功后启动独立轮询循环；返回是否成功</summary>
    public async Task<bool> StartAsync(ModbusConnectionSettings settings, int intervalMs)
    {
        if (IsRunning)
        {
            return true;
        }

        if (Points.Count == 0)
        {
            SetStatus(MonitorGroupStatus.Failed, LangStrings.Get("Poll_NoPoints"));
            return false;
        }

        SetStatus(MonitorGroupStatus.Connecting, LangStrings.Get("Status_Connecting"));
        try
        {
            DisposeClientCore();
            _client = _factory.Create(settings, ConnectionName);
            await _client.ConnectAsync();
        }
        catch (Exception ex)
        {
            Serilog.Log.ForContext<MonitorGroupViewModel>().Error(ex, "监控组连接失败 连接={Connection}", ConnectionName);
            DisposeClientCore();
            SetStatus(MonitorGroupStatus.Failed, LangStrings.Format("Status_ConnectFailed", ex.Message));
            return false;
        }

        _pollingCancellation = new CancellationTokenSource();
        var interval = Math.Max(50, intervalMs);
        _pollingLoop = Task.Run(() => RunPollingLoopAsync(interval, _pollingCancellation.Token));
        IsRunning = true;
        SetStatus(MonitorGroupStatus.Running, LangStrings.Get("Mon_GroupRunning"));
        return true;
    }

    /// <summary>停止监控（等待当前轮进行完或超时）并断开连接</summary>
    public async Task StopAsync()
    {
        StopPollingCore();
        try
        {
            await Task.Run(DisposeClientCore);
        }
        catch (ObjectDisposedException)
        {
            // 已释放时无需断开
        }

        IsRunning = false;
        SetStatus(MonitorGroupStatus.Stopped, LangStrings.Get("Mon_GroupStopped"));
    }

    /// <summary>标记分组不可用（连接不存在或周期无效），不影响已运行状态</summary>
    public void MarkUnreachable(string text)
    {
        if (!IsRunning)
        {
            SetStatus(MonitorGroupStatus.Failed, text);
        }
    }

    /// <summary>尝试加入点位；四个区地址空间相互独立，仅同从站同功能码同地址同类型视为重复</summary>
    public bool TryAddPoint(byte slaveId, string name, ModbusFunctionCode functionCode, ushort address, RegisterDataType dataType, IEnumerable<string>? userTags = null)
    {
        // 线圈/离散输入为位区，无数据类型概念，统一规范为 Bool
        if (functionCode is ModbusFunctionCode.ReadCoils or ModbusFunctionCode.ReadDiscreteInputs)
        {
            dataType = RegisterDataType.Bool;
        }

        lock (_pointsGate)
        {
            var duplicate = Points.Any(p =>
                p.SlaveId == slaveId
                && p.Address == address
                && p.FunctionCode == functionCode
                && p.DataType == dataType);
            if (duplicate)
            {
                return false;
            }

            Points.Add(CreateRow(slaveId, name, functionCode, address, dataType, userTags));
            SortPointsCore();
            RebuildVisiblePoints();
        }

        return true;
    }

    /// <summary>从工程配置恢复点位（含从站号与用户标签；加载用，不触发保存）</summary>
    public void LoadPoint(MonitorPointConfig point)
    {
        // 老格式工程位区点位可能带寄存器类型，加载时规范为 Bool
        var dataType = point.FunctionCode is ModbusFunctionCode.ReadCoils or ModbusFunctionCode.ReadDiscreteInputs
            ? RegisterDataType.Bool
            : point.DataType;
        lock (_pointsGate)
        {
            Points.Add(CreateRow(point.SlaveId, point.Name, point.FunctionCode, point.Address, dataType, point.Tags));
            SortPointsCore();
            RebuildVisiblePoints();
        }
    }

    // 构造点位行并注入分组命令与保存回调
    private MonitorPointRow CreateRow(byte slaveId, string name, ModbusFunctionCode functionCode, ushort address, RegisterDataType dataType, IEnumerable<string>? userTags)
        => new(ConnectionName, slaveId, name, functionCode, address, dataType, userTags)
        {
            Owner = this,
            RequestDeleteCommand = RequestDeletePointCommand,
            WriteCommand = WritePointCommand,
            WriteCoilTrueCommand = WriteCoilTrueCommand,
            WriteCoilFalseCommand = WriteCoilFalseCommand,
            WriteRegisterOneCommand = WriteRegisterOneCommand,
            WriteRegisterZeroCommand = WriteRegisterZeroCommand,
            ReadOnceCommand = ReadPointOnceCommand,
            DeleteCommand = DeletePointCommand,
            SaveRequested = _onChanged,
        };

    private void StopPollingCore()
    {
        if (_pollingCancellation is null)
        {
            return;
        }

        _pollingCancellation.Cancel();
        try
        {
            _pollingLoop?.Wait(TimeSpan.FromSeconds(5));
        }
        catch (AggregateException)
        {
            // 循环内已捕获业务异常，此处仅吞掉取消传播
        }

        _pollingCancellation.Dispose();
        _pollingCancellation = null;
        _pollingLoop = null;
    }

    private void DisposeClientCore()
    {
        try
        {
            _client?.Disconnect();
            _client?.Dispose();
        }
        catch (ObjectDisposedException)
        {
            // 已释放时无需断开
        }

        _client = null;
    }

    /// <summary>统一设置分组状态与文案</summary>
    private void SetStatus(MonitorGroupStatus status, string text)
    {
        Status = status;
        StatusText = text;
    }

    // 按功能码、地址排序点位表（重排保留行对象引用，实时值不丢失）
    private void SortPointsCore()
    {
        var sorted = Points.OrderBy(p => p.FunctionCode).ThenBy(p => p.Address).ThenBy(p => p.SlaveId).ToList();
        Points.Clear();
        foreach (var row in sorted)
        {
            Points.Add(row);
        }
    }

    // 每周期逐点位读取：单点位失败不影响其他点位，结果统一调度回 UI 线程更新
    private Task RunPollingLoopAsync(int intervalMs, CancellationToken cancellationToken)
        => PollingLoopRunner.RunAsync(
            intervalMs,
            cancellationToken,
            () => _client,
            () =>
            {
                // 后台线程遍历前取快照，与 UI 线程的点位增删互斥；只轮询筛选结果表格中的点位
                lock (_pointsGate)
                {
                    return VisiblePoints.ToArray();
                }
            },
            (client, point) => ReadPollPointAsync(client, point.SlaveId, point),
            (updates, timestamp, elapsed) =>
            {
                foreach (var update in updates)
                {
                    if (update.IsFailed)
                    {
                        update.Point.MarkReadFailed();
                    }
                    else
                    {
                        update.Point.Update(update.Result!.Value);
                    }
                }

                StatusText = LangStrings.Format("Poll_LastRun", timestamp, elapsed);
            },
            new PollingCycleReporter(ConnectionName));

    // 线圈/离散输入按位读取（True/False），寄存器区按数据类型类型化读取；输入寄存器区自动路由到只读区
    private static async Task<RegisterRow> ReadPollPointAsync(IProtocolClient client, byte slaveId, MonitorPointRow point)
    {
        switch (point.FunctionCode)
        {
            case ModbusFunctionCode.ReadCoils:
                {
                    var coils = await client.ReadCoilsAsync(slaveId, point.Address, 1);
                    return new RegisterRow(point.Address, coils[0] ? "True" : "False", string.Empty);
                }

            case ModbusFunctionCode.ReadDiscreteInputs:
                {
                    var inputs = await client.ReadDiscreteInputsAsync(slaveId, point.Address, 1);
                    return new RegisterRow(point.Address, inputs[0] ? "True" : "False", string.Empty);
                }
        }

        var area = point.FunctionCode == ModbusFunctionCode.ReadInputRegisters ? RegisterArea.Input : RegisterArea.Holding;
        RegisterRow[] rows = point.DataType switch
        {
            RegisterDataType.Int16 => RegisterRowFormat.FromInt16s(point.Address, await client.ReadInt16sAsync(slaveId, point.Address, 1, area)),
            RegisterDataType.UInt16 => RegisterRowFormat.FromUInt16s(point.Address, await client.ReadUInt16sAsync(slaveId, point.Address, 1, area)),
            RegisterDataType.Int32 => RegisterRowFormat.FromInt32s(point.Address, await client.ReadInt32sAsync(slaveId, point.Address, 1, area)),
            RegisterDataType.UInt32 => RegisterRowFormat.FromUInt32s(point.Address, await client.ReadUInt32sAsync(slaveId, point.Address, 1, area)),
            RegisterDataType.Int64 => RegisterRowFormat.FromInt64s(point.Address, await client.ReadInt64sAsync(slaveId, point.Address, 1, area)),
            RegisterDataType.UInt64 => RegisterRowFormat.FromUInt64s(point.Address, await client.ReadUInt64sAsync(slaveId, point.Address, 1, area)),
            RegisterDataType.Float32 => RegisterRowFormat.FromFloat32s(point.Address, await client.ReadFloatsAsync(slaveId, point.Address, 1, area)),
            _ => RegisterRowFormat.FromFloat64s(point.Address, await client.ReadDoublesAsync(slaveId, point.Address, 1, area)),
        };
        return rows[0];
    }

    #endregion
}

/// <summary>PLC点位监控页：多连接分组监控、顶部添加点位与行内写入</summary>
public partial class PlcMonitorViewModel : LocalizationAwareViewModelBase
{
    #region 字段与构造

    private readonly IProtocolClientFactory _factory;
    private readonly PlcClientViewModel _client;
    private readonly IDialogService _dialogService;

    /// <summary>监控点位发生变更时触发（由外壳订阅并自动保存工程）</summary>
    public event EventHandler? ProjectChanged;

    public PlcMonitorViewModel(IProtocolClientFactory factory, PlcClientViewModel client, PollerProject project, IDialogService dialogService)
    {
        _factory = factory;
        _client = client;
        _dialogService = dialogService;

        foreach (var groupConfig in project.MonitorGroups)
        {
            var group = CreateMonitorGroup(groupConfig.ConnectionName);
            SubscribeGroup(group);
            foreach (var point in groupConfig.Points)
            {
                group.LoadPoint(point);
            }

            Groups.Add(group);
        }

        Groups.CollectionChanged += (_, _) => RefreshTagFilters();
        ProjectChanged += (_, _) => OnMonitorPointsChanged();
        // 连接删除时级联移除其监控分组
        _client.Connections.CollectionChanged += OnConnectionsChanged;
        _client.ConnectionRenamed += OnConnectionRenamed;
        // 启动加载工程后立即重建标签候选与筛选（此时无变更事件）
        OnMonitorPointsChanged();
        RefreshRunState();

        foreach (var scriptConfig in project.MonitorWriteScripts)
        {
            WriteScripts.Add(new MonitorWriteScriptViewModel(this, scriptConfig));
        }

        if (WriteScripts.Count > 0)
        {
            SelectedWriteScript = WriteScripts[0];
        }

        RefreshWritePointOptions();
    }

    #endregion

    #region 可观察属性与分组

    /// <summary>监控分组列表（每组绑定一个已保存连接）</summary>
    public ObservableCollection<MonitorGroupViewModel> Groups { get; } = [];

    /// <summary>筛选后的分组列表（按标签与点位名称匹配过滤，供页面展示与全局启停）</summary>
    public ObservableCollection<MonitorGroupViewModel> FilteredGroups { get; } = [];

    /// <summary>是否没有任何监控分组（控制空态提示显隐）</summary>
    public bool HasNoGroups => Groups.Count == 0;

    /// <summary>筛选生效但无匹配分组（控制无匹配提示显隐）</summary>
    public bool HasNoMatches => Groups.Count > 0 && FilteredGroups.Count == 0;

    /// <summary>标签筛选项（由全部监控点位的标签聚合，勾选即纳入筛选）</summary>
    public ObservableCollection<TagFilterItem> TagFilters { get; } = [];

    /// <summary>筛选按钮摘要文案（未勾选显示全部标签，勾选显示标签名列表）</summary>
    public string TagFilterSummary
    {
        get
        {
            var selected = TagFilters.Where(t => t.IsChecked).Select(t => t.Name).ToList();
            return selected.Count == 0 ? LangStrings.Get("Mon_TagAll") : string.Join(", ", selected);
        }
    }

    /// <summary>点位名称搜索关键字（模糊匹配，空表示全部）</summary>
    [ObservableProperty]
    public partial string PointSearchText { get; set; } = string.Empty;

    /// <summary>是否有点位名称搜索关键字（控制清除按钮显隐）</summary>
    public bool HasPointSearchText => !string.IsNullOrWhiteSpace(PointSearchText);

    partial void OnPointSearchTextChanged(string value)
    {
        ApplyMonitorFilter();
        OnPropertyChanged(nameof(HasPointSearchText));
    }

    /// <summary>全局状态文案</summary>
    [ObservableProperty]
    public partial string MonStatusText { get; set; } = LangStrings.Get("Mon_Idle");

    /// <summary>是否有分组监控中（控制全局启停按钮可用性）</summary>
    [ObservableProperty]
    public partial bool IsAnyRunning { get; set; }

    /// <summary>ComboBox 选项：监控功能码（决定监控区）</summary>
    public static ModbusFunctionCode[] PollingOptions { get; } =
    [
        ModbusFunctionCode.ReadCoils,
        ModbusFunctionCode.ReadDiscreteInputs,
        ModbusFunctionCode.ReadHoldingRegisters,
        ModbusFunctionCode.ReadInputRegisters,
    ];

    /// <summary>ComboBox 选项：点位解码数据类型</summary>
    public static RegisterDataType[] DataTypeOptions { get; } =
    [
        RegisterDataType.Int16,
        RegisterDataType.UInt16,
        RegisterDataType.Int32,
        RegisterDataType.UInt32,
        RegisterDataType.Float32,
        RegisterDataType.Int64,
        RegisterDataType.UInt64,
        RegisterDataType.Float64,
    ];

    #endregion

    #region 添加点位（可观察属性）

    /// <summary>可选源连接（实时复用客户端管理页连接列表）</summary>
    public ObservableCollection<ConnectionViewModel> SourceConnections => _client.Connections;

    /// <summary>选中的源连接（新增点位归属的连接）</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSubmitNewPoint))]
    public partial ConnectionViewModel? SelectedSourceConnection { get; set; }

    /// <summary>添加点位状态文案</summary>
    [ObservableProperty]
    public partial string AddPointStatusText { get; set; } = " ";

    /// <summary>新点位：功能码</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewPointDataTypeOptions))]
    [NotifyPropertyChangedFor(nameof(NewPointTypeError))]
    [NotifyPropertyChangedFor(nameof(CanSubmitNewPoint))]
    public partial ModbusFunctionCode NewPointFunctionCode { get; set; } = ModbusFunctionCode.ReadHoldingRegisters;

    /// <summary>点位数据类型全量选项（固定实例，避免 ComboBox 因选项列表重建而丢选中态）</summary>
    private static readonly RegisterDataType[] AllTypeOptions =
    [
        RegisterDataType.Bool,
        RegisterDataType.Int16,
        RegisterDataType.UInt16,
        RegisterDataType.Int32,
        RegisterDataType.UInt32,
        RegisterDataType.Int64,
        RegisterDataType.UInt64,
        RegisterDataType.Float32,
        RegisterDataType.Float64,
    ];

    /// <summary>新点位数据类型选项（包含全部类型；与功能码不兼容的组合在切换/添加时自动纠正）</summary>
    public RegisterDataType[] NewPointDataTypeOptions
        => AllTypeOptions;

    /// <summary>数据类型下拉选中索引（索引驱动选中，规避动态换源时按值匹配失效）</summary>
    public int NewPointDataTypeIndex
    {
        get => Array.IndexOf(NewPointDataTypeOptions, NewPointDataType);
        set
        {
            // 用户在下拉中选择：写回数据类型（-1 为过渡态忽略）
            if (value >= 0 && value < NewPointDataTypeOptions.Length)
            {
                NewPointDataType = NewPointDataTypeOptions[value];
            }
        }
    }

    partial void OnNewPointDataTypeChanged(RegisterDataType value)
    {
        OnPropertyChanged(nameof(NewPointDataTypeIndex));
        OnPropertyChanged(nameof(NewPointTypeError));
        OnPropertyChanged(nameof(CanSubmitNewPoint));
    }

    partial void OnNewPointFunctionCodeChanged(ModbusFunctionCode value)
    {
        // 切换功能码时同步数据类型：位区固定 Bool，寄存器区从 Bool 切回时恢复 Int16
        if (value is ModbusFunctionCode.ReadCoils or ModbusFunctionCode.ReadDiscreteInputs)
        {
            NewPointDataType = RegisterDataType.Bool;
        }
        else if (NewPointDataType == RegisterDataType.Bool)
        {
            NewPointDataType = RegisterDataType.Int16;
        }

        // 选项列表已切换，始终通知索引刷新（覆盖值未变化的场景）
        OnPropertyChanged(nameof(NewPointDataTypeIndex));
    }


    /// <summary>新点位：名称（可空；批量添加且数量大于 1 时自动追加序号）</summary>
    [ObservableProperty]
    public partial string NewPointName { get; set; } = string.Empty;

    /// <summary>新点位：标签输入（逗号分隔，可空；连接名标签由分组自动附加）</summary>
    [ObservableProperty]
    public partial string NewPointTags { get; set; } = string.Empty;

    /// <summary>标签下拉候选（全部监控点位的已有标签聚合，随点位变化重建）</summary>
    public ObservableCollection<string> TagSuggestions { get; } = [];

    /// <summary>下拉中选中的候选标签（选中即追加到标签输入并清空，支持连续选择多个）</summary>
    [ObservableProperty]
    public partial string? SelectedTagSuggestion { get; set; }

    partial void OnSelectedTagSuggestionChanged(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        var tags = NewPointTags
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct()
            .ToList();
        if (!tags.Contains(value))
        {
            tags.Add(value);
        }

        // 追加后保留尾逗号，方便继续输入下一个标签
        NewPointTags = string.Join(",", tags) + ",";
        SelectedTagSuggestion = null;
    }

    /// <summary>新点位：从站号</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewPointSlaveIdError))]
    [NotifyPropertyChangedFor(nameof(CanSubmitNewPoint))]
    public partial string NewPointSlaveId { get; set; } = "1";

    /// <summary>新点位：起始地址</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewPointAddressError))]
    [NotifyPropertyChangedFor(nameof(CanSubmitNewPoint))]
    public partial string NewPointAddress { get; set; } = "0";

    /// <summary>新点位：批量添加数量（地址按类型寄存器数步进）</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewPointCountError))]
    [NotifyPropertyChangedFor(nameof(CanSubmitNewPoint))]
    public partial string NewPointCount { get; set; } = "1";

    /// <summary>新点位：解码数据类型</summary>
    [ObservableProperty]
    public partial RegisterDataType NewPointDataType { get; set; } = RegisterDataType.Int16;

    /// <summary>从站号行内错误文案（通过为 null）</summary>
    public string? NewPointSlaveIdError
        => byte.TryParse(NewPointSlaveId, out _) ? null : LangStrings.Format("Val_SlaveIdRange", 0, 255);

    /// <summary>起始地址行内错误文案（通过为 null）</summary>
    public string? NewPointAddressError
        => ushort.TryParse(NewPointAddress, out _) ? null : LangStrings.Get("Val_AddressRange");

    /// <summary>数量行内错误文案（通过为 null）</summary>
    public string? NewPointCountError
        => ushort.TryParse(NewPointCount, out var count) && count > 0 ? null : LangStrings.Get("Val_CountRange");

    /// <summary>数据类型与功能码是否匹配（位区仅 Bool、寄存器区不支持 Bool；通过为 null）</summary>
    public string? NewPointTypeError
    {
        get
        {
            var isBitArea = NewPointFunctionCode is ModbusFunctionCode.ReadCoils or ModbusFunctionCode.ReadDiscreteInputs;
            return isBitArea != (NewPointDataType == RegisterDataType.Bool) ? LangStrings.Get("Mon_TypeMismatch") : null;
        }
    }

    /// <summary>新增点位表单是否可提交（已选连接且各字段行内校验通过）</summary>
    public bool CanSubmitNewPoint
        => SelectedSourceConnection is not null
           && NewPointSlaveIdError is null
           && NewPointAddressError is null
           && NewPointCountError is null
           && NewPointTypeError is null;

    #endregion

    #region 命令

    /// <summary>快速清空点位名称搜索输入并恢复全部点位</summary>
    [RelayCommand]
    private void ClearPointSearch()
        => PointSearchText = string.Empty;

    /// <summary>手动新增点位：选中连接后按功能码/起始地址/数量/数据类型批量生成</summary>
    [RelayCommand]
    private void AddPoint()
    {
        var connection = SelectedSourceConnection;
        if (connection is null)
        {
            AddPointStatusText = LangStrings.Get("Mon_SelectConnection");
            return;
        }

        // 行内校验与提交同源：任一字段未通过即拒绝，文案与行内提示一致
        if (NewPointSlaveIdError is not null || NewPointAddressError is not null || NewPointCountError is not null)
        {
            AddPointStatusText = LangStrings.Get("Status_ParseInvalid");
            return;
        }

        // 位区仅支持 Bool，寄存器区不支持 Bool：不兼容组合直接拒绝
        if (NewPointTypeError is not null)
        {
            AddPointStatusText = LangStrings.Get("Mon_TypeMismatch");
            return;
        }

        byte.TryParse(NewPointSlaveId, out var slaveId);
        ushort.TryParse(NewPointAddress, out var startAddress);
        ushort.TryParse(NewPointCount, out var count);

        var userTags = NewPointTags
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(t => t != connection.Name)
            .Distinct()
            .ToList();

        var group = GetOrCreateGroup(connection.Name);
        var step = RegisterDataTypeInfo.RegisterCount(NewPointDataType);
        var added = 0;
        var skipped = 0;
        for (var i = 0; i < count; i++)
        {
            var offset = (uint)(i * step);
            if (startAddress + offset > ushort.MaxValue)
            {
                // 剩余点位地址越界，不再生成
                break;
            }

            // 数量大于 1 且填了名称时按序号区分，避免整批同名
            var pointName = count == 1 ? NewPointName.Trim() : string.IsNullOrWhiteSpace(NewPointName) ? string.Empty : $"{NewPointName.Trim()}{i + 1}";
            if (group.TryAddPoint(slaveId, pointName, NewPointFunctionCode, (ushort)(startAddress + offset), NewPointDataType, userTags))
            {
                added++;
            }
            else
            {
                skipped++;
            }
        }

        if (added > 0)
        {
            // 添加成功后清空点位名称与标签输入，便于连续录入
            NewPointName = string.Empty;
            NewPointTags = string.Empty;
            OnGroupChanged();
        }

        AddPointStatusText = LangStrings.Format("Poll_PointsAdded", added, skipped);
    }

    /// <summary>带确认删除点位（移动端详情页入口）：确认后转调所属分组既有删除；分组监控中不执行</summary>
    [RelayCommand(CanExecute = nameof(CanRequestDeletePoint))]
    private async Task RequestDeletePointAsync(MonitorPointRow? row)
    {
        if (row?.Owner is not { } group || group.IsRunning)
        {
            return;
        }

        var display = string.IsNullOrWhiteSpace(row.Name) ? $"{row.AreaDisplay} {row.Address}" : row.Name;
        if (!await _dialogService.ShowConfirmAsync(
                LangStrings.Get("Mobile_DeletePointTitle"),
                LangStrings.Format("Mobile_DeletePointMessage", display)))
        {
            return;
        }

        group.DeletePointCommand.Execute(row);
    }

    private bool CanRequestDeletePoint(MonitorPointRow? row) => row?.Owner is { IsRunning: false };

    /// <summary>带确认删除连接下的全部监控点位（移动端分组卡片入口）：确认后清空该连接的分组；分组监控中不执行</summary>
    [RelayCommand(CanExecute = nameof(CanRequestClearGroupPoints))]
    private async Task RequestClearGroupPointsAsync(MonitorGroupViewModel? group)
    {
        if (group is null || !CanRequestClearGroupPoints(group))
        {
            return;
        }

        if (!await _dialogService.ShowConfirmAsync(
                LangStrings.Get("Mobile_DeleteConnectionPointsTitle"),
                LangStrings.Format("Mobile_DeleteConnectionPointsMessage", group.ConnectionName, CountPointsFor(group.ConnectionName))))
        {
            return;
        }

        // 确认框等待期间分组可能已开始监控，执行前逐组复核
        foreach (var target in Groups.Where(g => g.ConnectionName == group.ConnectionName && !g.IsRunning).ToList())
        {
            target.ClearPoints();
        }
    }

    private bool CanRequestClearGroupPoints(MonitorGroupViewModel? group)
        => group is { IsRunning: false, Points.Count: > 0 };

    /// <summary>全部开始：只针对筛选结果，自动连接并启动监控，单个失败不阻塞其他</summary>
    [RelayCommand]
    private async Task StartAllAsync()
    {
        if (FilteredGroups.Count == 0)
        {
            MonStatusText = LangStrings.Get("Mon_NoGroups");
            return;
        }

        MonStatusText = LangStrings.Get("Mon_Starting");
        var results = await Task.WhenAll(FilteredGroups.Select(StartGroupAsync));
        var ok = results.Count(r => r);
        MonStatusText = ok == FilteredGroups.Count
            ? LangStrings.Get("Mon_Started")
            : LangStrings.Format("Mon_PartialStart", ok, FilteredGroups.Count - ok);
        RefreshRunState();
    }

    /// <summary>全部停止：只针对筛选结果，停轮询并断开</summary>
    [RelayCommand]
    private async Task StopAllAsync()
    {
        await Task.WhenAll(FilteredGroups.Select(g => g.StopAsync()));
        MonStatusText = LangStrings.Get("Mon_Stopped");
        RefreshRunState();
    }

    #endregion

    #region 连接级联

    /// <summary>指定连接名下的监控点位数，供删除连接前的确认文案使用</summary>
    public int CountPointsFor(string connectionName)
        => Groups.Where(g => g.ConnectionName == connectionName).Sum(g => g.Points.Count);

    // 连接删除后分组按名查找参数会失效，且分组自带客户端会继续轮询已删除的设备，必须级联移除并先停止轮询
    private void OnConnectionsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action != NotifyCollectionChangedAction.Remove)
        {
            return;
        }

        foreach (var connection in e.OldItems?.OfType<ConnectionViewModel>() ?? [])
        {
            _ = RemoveGroupsForConnectionAsync(connection.Name);
        }
    }

    private async Task RemoveGroupsForConnectionAsync(string connectionName)
    {
        var removed = Groups.Where(g => g.ConnectionName == connectionName).ToList();
        if (removed.Count == 0)
        {
            return;
        }

        // 先同步移除分组并刷新派生状态，让界面与工程保存立即一致；停止轮询在后台完成
        foreach (var group in removed)
        {
            Groups.Remove(group);
        }

        if (SelectedSourceConnection?.Name == connectionName)
        {
            SelectedSourceConnection = null;
        }

        RefreshWritePointOptions();
        ProjectChanged?.Invoke(this, EventArgs.Empty);

        foreach (var group in removed)
        {
            try
            {
                await group.StopAsync();
            }
            catch (Exception ex)
            {
                Serilog.Log.ForContext<PlcMonitorViewModel>().Warning(ex, "停止已删除连接的监控分组失败：{ConnectionName}", connectionName);
            }
        }
    }

    // 连接改名后分组、点位行与写入脚本步骤都按新名定位，否则会显示"未找到关联连接"或"点位不存在"
    private void OnConnectionRenamed(object? sender, ConnectionRenamedEventArgs e)
    {
        foreach (var group in Groups.Where(g => g.ConnectionName == e.OldName))
        {
            group.Rename(e.NewName);
        }

        foreach (var step in WriteScripts.SelectMany(script => script.Steps).OfType<MonitorWriteStepViewModel>())
        {
            if (step.Config.ConnectionName == e.OldName)
            {
                step.Config.ConnectionName = e.NewName;
            }
        }

        foreach (var script in WriteScripts)
        {
            script.RefreshSteps();
        }

        RefreshWritePointOptions();
        ProjectChanged?.Invoke(this, EventArgs.Empty);
    }

    #endregion

    #region 私有方法

    /// <summary>获取或创建指定连接的监控分组</summary>
    private MonitorGroupViewModel GetOrCreateGroup(string connectionName)
    {
        var group = Groups.FirstOrDefault(g => g.ConnectionName == connectionName);
        if (group is null)
        {
            group = CreateMonitorGroup(connectionName);
            SubscribeGroup(group);
            Groups.Add(group);
            // 搜索进行中新建的分组同样只显示匹配点位
            group.SetPointNameFilter(PointSearchText);
        }

        return group;
    }

    // 创建监控分组并注入临时写入所需连接参数提供器
    // 连接改名后分组名会变化，参数解析按分组当前名动态查找
    private MonitorGroupViewModel CreateMonitorGroup(string connectionName)
    {
        var group = new MonitorGroupViewModel(_factory, connectionName, OnGroupChanged);
        group.ConnectionSettingsResolver = GetConnectionSettings;
        group.Page = this;
        group.RequestDeletePointCommand = RequestDeletePointCommand;
        return group;
    }

    // 获取当前连接参数；连接缺失或参数无效时不执行临时写入
    private ModbusConnectionSettings? GetConnectionSettings(string connectionName)
    {
        var connection = _client.Connections.FirstOrDefault(c => c.Name == connectionName);
        return connection is not null && connection.TryBuildSettings(out var settings) ? settings : null;
    }

    /// <summary>启动单个分组：解析连接当前参数与轮询周期后交由分组启动</summary>
    private async Task<bool> StartGroupAsync(MonitorGroupViewModel group)
    {
        var connection = _client.Connections.FirstOrDefault(c => c.Name == group.ConnectionName);
        if (connection is null)
        {
            group.MarkUnreachable(LangStrings.Get("Mon_GroupMissing"));
            return false;
        }

        if (!int.TryParse(connection.PollingIntervalMs, out var interval))
        {
            group.MarkUnreachable(LangStrings.Get("Poll_InvalidParams"));
            return false;
        }

        return await group.StartAsync(connection.BuildSettings(), interval);
    }


    /// <summary>分组运行状态变化时刷新全局启停按钮可用性</summary>
    private void SubscribeGroup(MonitorGroupViewModel group)
    {
        group.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MonitorGroupViewModel.IsRunning))
            {
                group.ReadPointOnceCommand.NotifyCanExecuteChanged();
                RefreshRunState();
            }
        };
    }

    /// <summary>监控点位或脚本变更后通知外壳保存工程</summary>
    internal void OnGroupChanged()
        => ProjectChanged?.Invoke(this, EventArgs.Empty);

    /// <summary>监控点位变更后清理点位已清空的分组（不再展示到筛选结果区），再刷新筛选</summary>
    private void OnMonitorPointsChanged()
    {
        foreach (var group in Groups.Where(g => g.Points.Count == 0).ToList())
        {
            Groups.Remove(group);
        }

        RefreshTagSuggestions();
        RefreshTagFilters();
    }

    /// <summary>重建标签筛选项并保持勾选状态，随后刷新过滤结果</summary>
    private void RefreshTagFilters()
    {
        var checkedNames = TagFilters.Where(t => t.IsChecked).Select(t => t.Name).ToHashSet();
        TagFilters.Clear();
        foreach (var tag in EnumerateTagNames())
        {
            var item = new TagFilterItem(tag) { IsChecked = checkedNames.Contains(tag) };
            item.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(TagFilterItem.IsChecked))
                {
                    ApplyMonitorFilter();
                }
            };
            TagFilters.Add(item);
        }

        ApplyMonitorFilter();
    }

    /// <summary>重建标签下拉候选（排除连接名隐藏标签，仅聚合用户标签；不保留选择态）</summary>
    private void RefreshTagSuggestions()
    {
        var connectionNames = Groups.Select(g => g.ConnectionName).ToHashSet(StringComparer.Ordinal);
        TagSuggestions.Clear();
        foreach (var tag in EnumerateTagNames().Where(t => !connectionNames.Contains(t)))
        {
            TagSuggestions.Add(tag);
        }
    }

    /// <summary>聚合全部点位的标签（含连接名标签，去重排序）</summary>
    private IEnumerable<string> EnumerateTagNames()
        => Groups
            .SelectMany(g => g.Points)
            .SelectMany(p => p.TagsText.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(t => t, StringComparer.Ordinal);

    /// <summary>外部强制刷新过滤（搜索框 TextChanged 兜底路径，绕过绑定时序）</summary>
    public void RefreshMonitorFilter()
        => ApplyMonitorFilter();

    /// <summary>按勾选标签与点位名称关键字过滤展示的分组（未勾选标签时全部显示；名称不区分大小写包含匹配）</summary>
    private void ApplyMonitorFilter()
    {
        var selectedTags = TagFilters.Where(t => t.IsChecked).Select(t => t.Name).ToHashSet(StringComparer.Ordinal);
        var matchAllTags = selectedTags.Count == 0;
        var keyword = PointSearchText.Trim();

        FilteredGroups.Clear();
        foreach (var group in Groups)
        {
            // 名称关键字先下发给分组过滤点位，分组自身仅按标签与匹配点位决定显隐
            group.SetPointNameFilter(keyword);
            if (IsGroupVisible(group, selectedTags, matchAllTags, keyword))
            {
                FilteredGroups.Add(group);
            }
        }

        OnPropertyChanged(nameof(TagFilterSummary));
        OnPropertyChanged(nameof(HasNoGroups));
        OnPropertyChanged(nameof(HasNoMatches));
    }

    /// <summary>分组是否满足标签勾选与名称关键字条件</summary>
    private bool IsGroupVisible(MonitorGroupViewModel group, HashSet<string> selectedTags, bool matchAllTags, string keyword)
    {
        var matchesTag = matchAllTags || group.Points.Any(p =>
            p.TagsText
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Any(selectedTags.Contains));
        var matchesKeyword = keyword.Length == 0
            || group.Points.Any(p => p.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase));
        return matchesTag && matchesKeyword;
    }

    /// <summary>刷新全局启停按钮可用性</summary>
    private void RefreshRunState()
        => IsAnyRunning = Groups.Any(g => g.IsRunning);

    /// <summary>导出监控点位配置（供工程保存）</summary>
    public List<MonitorGroupConfig> ExportMonitorGroups()
        => Groups
            .Where(g => g.Points.Count > 0)
            .Select(g => new MonitorGroupConfig
            {
                ConnectionName = g.ConnectionName,
                Points = g.Points
                    .Select(p => new MonitorPointConfig
                    {
                        Name = p.Name,
                        SlaveId = p.SlaveId,
                        FunctionCode = p.FunctionCode,
                        Address = p.Address,
                        DataType = p.DataType,
                        Tags = p.UserTags.ToList(),
                    })
                    .ToList(),
            })
            .ToList();

    #endregion

    #region 一键写入脚本

    /// <summary>一键写入脚本集合（可跨连接）</summary>
    public ObservableCollection<MonitorWriteScriptViewModel> WriteScripts { get; } = [];

    /// <summary>可选点位集合（来自全部监控分组的可写点位，不受搜索过滤影响）</summary>
    public ObservableCollection<MonitorWritePointViewModel> WritePointOptions { get; } = [];

    /// <summary>当前编辑的脚本</summary>
    [ObservableProperty]
    public partial MonitorWriteScriptViewModel? SelectedWriteScript { get; set; }

    /// <summary>当前选择的点位</summary>
    [ObservableProperty]
    public partial MonitorWritePointViewModel? SelectedWritePoint { get; set; }

    /// <summary>新建脚本名称输入</summary>
    [ObservableProperty]
    public partial string NewWriteScriptName { get; set; } = string.Empty;

    /// <summary>添加点位时同步输入的写入值；选择点位后先带出行内写入值</summary>
    [ObservableProperty]
    public partial string NewWriteStepValueText { get; set; } = string.Empty;

    /// <summary>脚本操作状态提示</summary>
    [ObservableProperty]
    public partial string? WriteScriptStatusText { get; set; }

    /// <summary>是否存在脚本</summary>
    public bool HasWriteScripts => WriteScripts.Count > 0;

    /// <summary>是否已选中脚本</summary>
    public bool HasSelectedWriteScript => SelectedWriteScript is not null;

    /// <summary>是否存在可选点位</summary>
    public bool HasWritePoints => WritePointOptions.Count > 0;

    /// <summary>语言热切换后刷新点位行、下拉展示与计算文案</summary>
    protected override void OnCultureChangedCore()
    {
        foreach (var group in Groups)
        {
            group.RefreshLocalization();
        }

        foreach (var option in WritePointOptions)
        {
            option.RefreshLocalization();
        }

        OnPropertyChanged(nameof(TagFilterSummary));
        OnPropertyChanged(nameof(NewWriteStepValuePlaceholder));
    }

    /// <summary>写入值输入提示；线圈点位提示可接受的文本</summary>
    public string NewWriteStepValuePlaceholder => SelectedWritePoint?.Row.IsCoilWritable == true
        ? LangStrings.Get("Mon_BoolValuePlaceholder")
        : LangStrings.Get("Mon_WriteValuePlaceholder");

    partial void OnSelectedWritePointChanged(MonitorWritePointViewModel? value)
    {
        NewWriteStepValueText = value?.Row.WriteValue ?? string.Empty;
        OnPropertyChanged(nameof(NewWriteStepValuePlaceholder));
    }

    partial void OnSelectedWriteScriptChanged(MonitorWriteScriptViewModel? value)
    {
        OnPropertyChanged(nameof(HasWriteScripts));
        OnPropertyChanged(nameof(HasSelectedWriteScript));
    }

    /// <summary>新建脚本（名称非空且工程内唯一）</summary>
    [RelayCommand]
    private void AddWriteScript()
    {
        WriteScriptStatusText = null;
        var name = NewWriteScriptName.Trim();
        if (name.Length == 0)
        {
            WriteScriptStatusText = LangStrings.Get("Mon_ScriptNameRequired");
            return;
        }

        if (WriteScripts.Any(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            WriteScriptStatusText = LangStrings.Get("Mon_ScriptNameExists");
            return;
        }

        var script = new MonitorWriteScriptViewModel(this, new MonitorWriteScriptConfig { Name = name });
        WriteScripts.Add(script);
        SelectedWriteScript = script;
        NewWriteScriptName = string.Empty;
        OnPropertyChanged(nameof(HasWriteScripts));
        WriteScriptStatusText = LangStrings.Get("Mon_ScriptAdded");
        OnGroupChanged();
    }

    /// <summary>删除脚本（确认后保留其引用的连接与点位不变）</summary>
    [RelayCommand]
    private async Task RemoveWriteScriptAsync(MonitorWriteScriptViewModel? script)
    {
        if (script is null)
        {
            return;
        }

        var confirmed = await _dialogService.ShowConfirmAsync(
            LangStrings.Get("Mon_DeleteScriptTitle"),
            LangStrings.Format("Mon_DeleteScriptMessage", script.Name));
        if (!confirmed)
        {
            return;
        }

        WriteScripts.Remove(script);
        if (SelectedWriteScript == script)
        {
            SelectedWriteScript = WriteScripts.FirstOrDefault();
        }

        OnPropertyChanged(nameof(HasWriteScripts));
        WriteScriptStatusText = LangStrings.Get("Mon_ScriptRemoved");
        OnGroupChanged();
    }

    /// <summary>向当前脚本添加选中的点位；添加前校验写入值合法性</summary>
    [RelayCommand]
    private void AddWriteStep()
    {
        WriteScriptStatusText = null;
        if (SelectedWriteScript is null)
        {
            WriteScriptStatusText = LangStrings.Get("Mon_NoScript");
            return;
        }

        if (SelectedWritePoint is null)
        {
            WriteScriptStatusText = LangStrings.Get("Mon_NoWritePoint");
            return;
        }

        var point = SelectedWritePoint;
        var valueText = NewWriteStepValueText.Trim();
        var isValid = point.Row.IsCoilWritable
            ? RegisterPanelParse.TryParseBool(valueText, out _)
            : RegisterPanelParse.TryParseValues(valueText, point.Row.DataType, out var values) && values.Length == 1;
        if (!isValid)
        {
            WriteScriptStatusText = LangStrings.Get("Mon_ScriptNewValueInvalid");
            return;
        }

        SelectedWriteScript.AddStep(new MonitorWriteStepConfig
        {
            ConnectionName = point.Group.ConnectionName,
            SlaveId = point.Row.SlaveId,
            FunctionCode = point.Row.FunctionCode,
            DataType = point.Row.DataType,
            Address = point.Row.Address,
            ValueText = valueText,
        });
        OnGroupChanged();
    }

    /// <summary>刷新可选点位并同步脚本步骤的失效状态（打开脚本弹框与执行前调用）</summary>
    public void RefreshWritePointOptions()
    {
        var selectedKey = SelectedWritePoint is null
            ? default((string ConnectionName, byte SlaveId, ModbusFunctionCode FunctionCode, RegisterDataType DataType, ushort Address)?)
            : GetMonitorPointKey(SelectedWritePoint);
        WritePointOptions.Clear();
        foreach (var group in Groups)
        {
            foreach (var row in group.Points.Where(p => p.IsCoilWritable || p.IsRegisterWritable))
            {
                WritePointOptions.Add(new MonitorWritePointViewModel(group, row));
            }
        }

        SelectedWritePoint = WritePointOptions.FirstOrDefault(p => GetMonitorPointKey(p) == selectedKey)
            ?? WritePointOptions.FirstOrDefault();
        OnPropertyChanged(nameof(HasWritePoints));

        // 点位可能已被删除，同步各脚本步骤的失效展示
        foreach (var script in WriteScripts)
        {
            script.RefreshSteps();
        }
    }

    /// <summary>执行脚本：先整体校验全部步骤，通过后按列表顺序写入；单步失败立即中止</summary>
    internal async Task ExecuteWriteScriptAsync(MonitorWriteScriptViewModel? script)
    {
        WriteScriptStatusText = null;
        if (script is null)
        {
            WriteScriptStatusText = LangStrings.Get("Mon_NoScript");
            return;
        }

        if (script.Steps.Count == 0)
        {
            WriteScriptStatusText = LangStrings.Get("Mon_ScriptNoSteps");
            return;
        }

        RefreshWritePointOptions();

        var prepared = new List<PreparedMonitorWriteStep>();
        foreach (var step in script.Steps)
        {
            var stepVm = (MonitorWriteStepViewModel)step;
            var point = FindMonitorPoint(stepVm.Config);
            var row = point?.Row;
            if (point is null || row is null)
            {
                WriteScriptStatusText = LangStrings.Format("Mon_ScriptPointMissing", stepVm.Sequence);
                return;
            }

            if (row.IsCoilWritable)
            {
                if (!RegisterPanelParse.TryParseBool(stepVm.ValueText, out var boolValue))
                {
                    WriteScriptStatusText = LangStrings.Format("Mon_ScriptStepValueInvalid", stepVm.Sequence);
                    return;
                }

                prepared.Add(new PreparedMonitorWriteStep(stepVm.Sequence, point.Group, row, boolValue, null));
            }
            else
            {
                var valueText = stepVm.ValueText.Trim();
                if (!RegisterPanelParse.TryParseValues(valueText, row.DataType, out var values) || values.Length != 1)
                {
                    WriteScriptStatusText = LangStrings.Format("Mon_ScriptStepValueInvalid", stepVm.Sequence);
                    return;
                }

                prepared.Add(new PreparedMonitorWriteStep(stepVm.Sequence, point.Group, row, null, valueText));
            }
        }

        foreach (var item in prepared)
        {
            var success = await item.Group.WritePointCoreAsync(item.Row, item.CoilState, null, item.ValueText);
            if (!success)
            {
                // 具体失败原因已由分组写入核心上移到分组头，这里提示中止位置
                WriteScriptStatusText = LangStrings.Format("Mon_ScriptPartialFailed", script.Name, item.Sequence);
                return;
            }
        }

        WriteScriptStatusText = LangStrings.Format("Mon_ScriptExecuted", script.Name, prepared.Count);
    }

    /// <summary>按连接与点位坐标定位监控点位（供脚本步骤引用；只含可写点位）</summary>
    internal MonitorWritePointViewModel? FindMonitorPoint(MonitorWriteStepConfig config)
        => WritePointOptions.FirstOrDefault(p =>
            string.Equals(p.Group.ConnectionName, config.ConnectionName, StringComparison.Ordinal)
            && p.Row.SlaveId == config.SlaveId
            && p.Row.FunctionCode == config.FunctionCode
            && p.Row.DataType == config.DataType
            && p.Row.Address == config.Address);

    private static (string ConnectionName, byte SlaveId, ModbusFunctionCode FunctionCode, RegisterDataType DataType, ushort Address) GetMonitorPointKey(
        MonitorWritePointViewModel point)
        => (point.Group.ConnectionName, point.Row.SlaveId, point.Row.FunctionCode, point.Row.DataType, point.Row.Address);

    private sealed record PreparedMonitorWriteStep(
        int Sequence,
        MonitorGroupViewModel Group,
        MonitorPointRow Row,
        bool? CoilState,
        string? ValueText);

    /// <summary>导出监控页一键写入脚本（供工程保存）</summary>
    public List<MonitorWriteScriptConfig> ExportMonitorWriteScripts()
        => WriteScripts.Select(s => s.Config).ToList();

    #endregion
}

/// <summary>一键写入脚本：可跨连接按步骤顺序写入多个监控点位</summary>
public sealed partial class MonitorWriteScriptViewModel : WriteScriptViewModelBase
{
    #region 字段与构造

    private readonly PlcMonitorViewModel _page;

    internal MonitorWriteScriptViewModel(PlcMonitorViewModel page, MonitorWriteScriptConfig config)
    {
        _page = page;
        Config = config;
        Name = config.Name;
        foreach (var step in config.Steps)
        {
            AddStep(new MonitorWriteStepViewModel(this, step));
        }
    }

    internal MonitorWriteScriptConfig Config { get; }

    /// <summary>脚本名称</summary>
    [ObservableProperty]
    public partial string Name { get; set; }

    protected override string StepCountKey => "Mon_ScriptStepCount";
    partial void OnNameChanged(string value) => OnNameChangedCore(value);

    #endregion

    #region 基类钩子与步骤管理

    /// <summary>执行脚本（页面实现写入引擎）</summary>
    protected override Task ExecuteCore() => _page.ExecuteWriteScriptAsync(this);

    /// <summary>名称变更写回工程配置</summary>
    protected override void OnNameChangedCore(string value) => Config.Name = value;

    /// <summary>步骤在配置列表中的位置重排</summary>
    protected override void MoveStepCore(int index, int target)
    {
        var config = Config.Steps[index];
        Config.Steps.RemoveAt(index);
        Config.Steps.Insert(target, config);
    }

    /// <summary>从工程配置移除步骤</summary>
    protected override void RemoveStepCore(WriteStepViewModelBase step)
        => Config.Steps.Remove(((MonitorWriteStepViewModel)step).Config);

    /// <summary>添加步骤：先写入配置再交由基类刷新序号</summary>
    internal void AddStep(MonitorWriteStepConfig config)
    {
        Config.Steps.Add(config);
        AddStep(new MonitorWriteStepViewModel(this, config));
    }

    internal MonitorWritePointViewModel? FindPoint(MonitorWriteStepConfig config)
        => _page.FindMonitorPoint(config);

    #endregion
}

/// <summary>一键写入步骤：展示并编辑一个监控点位的写入值</summary>
public sealed partial class MonitorWriteStepViewModel : WriteStepViewModelBase
{
    #region 字段与构造

    private readonly MonitorWriteScriptViewModel _owner;

    internal MonitorWriteStepViewModel(MonitorWriteScriptViewModel owner, MonitorWriteStepConfig config) : base(owner)
    {
        _owner = owner;
        Config = config;
        ValueText = config.ValueText;
    }

    internal MonitorWriteStepConfig Config { get; }
    /// <summary>写入值文本；线圈点位支持 0/1/True/False</summary>
    [ObservableProperty]
    public partial string ValueText { get; set; }
    partial void OnValueTextChanged(string value) => OnValueChangedCore(value);

    /// <summary>目标连接名</summary>
    public string ConnectionName => Config.ConnectionName;

    /// <summary>目标从站号</summary>
    public byte SlaveId => Config.SlaveId;

    /// <summary>目标区类型显示名</summary>
    public string AreaDisplay => LangStrings.Get("FC_" + Config.FunctionCode);

    /// <summary>目标地址</summary>
    public ushort Address => Config.Address;

    /// <summary>目标数据类型简称</summary>

    public string TypeDisplay => RegisterDataTypeInfo.ShortName(Config.DataType);

    protected override string MissingPointText => LangStrings.Get("Mon_PointMissing");

    /// <summary>值文本变更写回工程配置</summary>
    protected override void OnValueChangedCore(string value) => Config.ValueText = value;

    /// <summary>解析步骤引用的监控点位名称</summary>
    protected override string? ResolvePointName() => _owner.FindPoint(Config)?.PointName;

    #endregion
}

/// <summary>一键写入点位选择项：包装监控分组与点位行</summary>
public sealed class MonitorWritePointViewModel : ViewModelBase
{
    public MonitorWritePointViewModel(MonitorGroupViewModel group, MonitorPointRow row)
    {
        Group = group;
        Row = row;
    }

    /// <summary>目标分组（提供连接名与写入链路）</summary>
    public MonitorGroupViewModel Group { get; }

    /// <summary>目标监控点位行</summary>
    public MonitorPointRow Row { get; }

    /// <summary>语言热切换后刷新下拉显示文本</summary>
    internal void RefreshLocalization()
    {
        OnPropertyChanged(nameof(PointName));
        OnPropertyChanged(nameof(Display));
    }
    /// <summary>点位名称；未命名时显示占位</summary>    /// <summary>点位名称；未命名时显示占位</summary>
    public string PointName => string.IsNullOrWhiteSpace(Row.Name)
        ? LangStrings.Get("Mon_PointUnnamed")
        : Row.Name;

    /// <summary>下拉显示文本；PLC 连接名放最前，便于按连接查找点位</summary>
    public string Display => string.Join(" / ",
    [
        Group.ConnectionName,
        PointName,
        LangStrings.Format("Mon_SlaveUnit", Row.SlaveId),
        LangStrings.Get("FC_" + Row.FunctionCode),
        Row.Address.ToString(),
        Row.TypeDisplay,
    ]);
}
