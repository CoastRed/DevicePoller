using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Client;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.History;
using DevicePoller.Core.Modbus;
using DevicePoller.Core.Polling;
using DevicePoller.Localization;
using DevicePoller.Services;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Runtime.ExceptionServices;
using DevicePoller.ViewModels.Base;

namespace DevicePoller.ViewModels.Plc;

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

    // 尚在后台收尾的轮询与连接；重新启动前需等它结束，否则串口可能仍被占用
    private Task _pendingShutdown = Task.CompletedTask;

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

    /// <summary>按连接名查询只读标记（由页面注入）</summary>
    internal Func<string, bool>? IsReadOnlyResolver { get; set; }

    /// <summary>所属连接是否只读</summary>
    public bool IsReadOnly => IsReadOnlyResolver?.Invoke(ConnectionName) ?? false;

    /// <summary>连接配置变化后刷新只读标记与写命令可用性</summary>
    internal void RefreshReadOnly()
    {
        OnPropertyChanged(nameof(IsReadOnly));
        WriteCoilTrueCommand.NotifyCanExecuteChanged();
        WriteCoilFalseCommand.NotifyCanExecuteChanged();
        WritePointCommand.NotifyCanExecuteChanged();
        WriteRegisterOneCommand.NotifyCanExecuteChanged();
        WriteRegisterZeroCommand.NotifyCanExecuteChanged();
    }

    private bool CanWrite(MonitorPointRow? row) => !IsReadOnly;

    /// <summary>历史录制器（由页面注入；不支持录制的设备为 null）</summary>
    internal HistoryRecorder? History { get; set; }

    /// <summary>分组是否在页面筛选结果中；被筛掉的分组只轮询录制点位</summary>
    internal bool IsInFilter { get; set; } = true;

    /// <summary>是否含需要录制的点位</summary>
    internal bool HasRecordedPoints => History is not null && Points.Any(p => p.IsRecorded);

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
            var executor = new PollExecutor(settings.RegisterWordOrder, new PollReadOptions());
            var result = (await executor.ReadAsync(temporaryClient, [row], SpecOf, CancellationToken.None))[0];
            if (result.Error is { } error)
            {
                ExceptionDispatchInfo.Throw(error);
            }

            row.Update(result.Value!);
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
            _ = BeginShutdown();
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

        _ = BeginShutdown();
        IsRunning = false;
        RebuildVisiblePoints();
        _onChanged();
    }

    /// <summary>线圈行快捷写入 True</summary>
    [RelayCommand(CanExecute = nameof(CanWrite))]
    private async Task WriteCoilTrueAsync(MonitorPointRow? row)
    {
        if (row is not null)
        {
            await WritePointCoreAsync(row, true);
        }
    }

    /// <summary>线圈行快捷写入 False</summary>
    [RelayCommand(CanExecute = nameof(CanWrite))]
    private async Task WriteCoilFalseAsync(MonitorPointRow? row)
    {
        if (row is not null)
        {
            await WritePointCoreAsync(row, false);
        }
    }

    /// <summary>寄存器行按写入值输入单值下发</summary>
    [RelayCommand(CanExecute = nameof(CanWrite))]
    private async Task WritePointAsync(MonitorPointRow? row)
    {
        if (row is not null)
        {
            await WritePointCoreAsync(row, null);
        }
    }

    /// <summary>寄存器行快捷写 1</summary>
    [RelayCommand(CanExecute = nameof(CanWrite))]
    private async Task WriteRegisterOneAsync(MonitorPointRow? row)
    {
        if (row is not null)
        {
            await WritePointCoreAsync(row, null, 1);
        }
    }

    /// <summary>寄存器行快捷写 0</summary>
    [RelayCommand(CanExecute = nameof(CanWrite))]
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
        // 行内写、快捷写与脚本步骤都经此处，只读连接在这里统一拦截
        if (IsReadOnly)
        {
            SetWriteStatus(row, LangStrings.Get("Status_ReadOnly"));
            return false;
        }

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
            SetWriteStatus(row, DescribeConnectFailure(ex, settings));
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
                // 快捷写给的是原始值，输入框与脚本值按工程值解释
                var transform = fixedRegisterValue is null ? row.Transform : PointValueTransform.Identity;
                if (row.Transform.BitIndex is not null || !transform.TryToRaw(writeValueText, row.DataType, out var values))
                {
                    SetWriteStatus(row, LangStrings.Format("Status_WriteValueInvalid", writeValueText));
                    return false;
                }

                writeValueText = transform.FormatWritten(row.DataType, values);
                await client.WriteRegistersAsync(row.SlaveId, row.Address, values, row.DataType);
            }

            SetWriteStatus(row, LangStrings.Format("Status_WriteValueSuccess", writeValueText));
            return true;
        }
        catch (WriteOutcomeUnknownException ex)
        {
            Serilog.Log.ForContext<MonitorGroupViewModel>().Warning(ex, "写值结果未知 连接={Connection} 从站={SlaveId} 地址={Address} 值={Value}", ConnectionName, row.SlaveId, row.Address, writeValueText);
            SetWriteStatus(row, LangStrings.Format("Status_WriteValueUnknown", writeValueText, ex.InnerException!.Message));
            return false;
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

    private static string DescribeConnectFailure(Exception error, ModbusConnectionSettings settings)
        => error is UnauthorizedAccessException
            ? LangStrings.Format("Status_PortBusy", settings.PortName)
            : LangStrings.Format("Status_ConnectFailed", error.Message);

    // 将单点写入结果上移到分组头；名称为空时用地址定位点位
    private void SetWriteStatus(MonitorPointRow row, string status)
        => LastWriteStatusText = LangStrings.Format("Status_WritePointResult", GetPointDisplayName(row), status);

    private static string GetPointDisplayName(MonitorPointRow row)
        => string.IsNullOrWhiteSpace(row.Name)
            ? row.Address.ToString(CultureInfo.InvariantCulture)
            : row.Name;

    /// <summary>启动监控：连接成功后启动独立轮询循环；返回是否成功</summary>
    public async Task<bool> StartAsync(ModbusConnectionSettings settings, int intervalMs, PollReadOptions? readOptions = null)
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
            await BeginShutdown();
            _client = _factory.Create(settings, ConnectionName);
            await _client.ConnectAsync();
        }
        catch (Exception ex)
        {
            Serilog.Log.ForContext<MonitorGroupViewModel>().Error(ex, "监控组连接失败 连接={Connection}", ConnectionName);
            _ = BeginShutdown();
            SetStatus(MonitorGroupStatus.Failed, DescribeConnectFailure(ex, settings));
            return false;
        }

        var client = _client;
        _pollingCancellation = new CancellationTokenSource();
        var token = _pollingCancellation.Token;
        var interval = Math.Max(50, intervalMs);
        var executor = new PollExecutor(settings.RegisterWordOrder, readOptions ?? new PollReadOptions());
        _pollingLoop = Task.Run(() => RunPollingLoopAsync(client, executor, interval, token));
        IsRunning = true;
        SetStatus(MonitorGroupStatus.Running, LangStrings.Get("Mon_GroupRunning"));
        return true;
    }

    /// <summary>停止监控并断开连接：状态立即切换，返回的任务在后台收尾完成后结束</summary>
    public Task StopAsync()
    {
        var shutdown = BeginShutdown();
        IsRunning = false;
        SetStatus(MonitorGroupStatus.Stopped, LangStrings.Get("Mon_GroupStopped"));
        return shutdown;
    }

    /// <summary>标记分组不可用（连接不存在或周期无效），不影响已运行状态</summary>
    public void MarkUnreachable(string text)
    {
        if (!IsRunning)
        {
            SetStatus(MonitorGroupStatus.Failed, text);
        }
    }

    /// <summary>尝试加入点位；四个区地址空间相互独立，仅同从站同功能码同地址同类型同位号视为重复</summary>
    public bool TryAddPoint(byte slaveId, string name, ModbusFunctionCode functionCode, ushort address, RegisterDataType dataType, IEnumerable<string>? userTags = null, PointValueTransform? transform = null)
    {
        // 线圈/离散输入为位区，无数据类型概念，统一规范为 Bool
        if (functionCode is ModbusFunctionCode.ReadCoils or ModbusFunctionCode.ReadDiscreteInputs)
        {
            dataType = RegisterDataType.Bool;
        }

        var bitIndex = transform?.Normalize(functionCode, dataType).BitIndex;
        lock (_pointsGate)
        {
            var duplicate = Points.Any(p =>
                p.SlaveId == slaveId
                && p.Address == address
                && p.FunctionCode == functionCode
                && p.DataType == dataType
                && p.Transform.BitIndex == bitIndex);
            if (duplicate)
            {
                return false;
            }

            Points.Add(CreateRow(slaveId, name, functionCode, address, dataType, userTags, transform));
            SortPointsCore();
            RebuildVisiblePoints();
        }

        return true;
    }

    /// <summary>批量加入点位（导入用），重复项跳过并返回实际加入数；整批只排序一次，不触发保存</summary>
    public int AddPoints(IEnumerable<MonitorPointConfig> points)
    {
        var added = 0;
        lock (_pointsGate)
        {
            var keys = Points.Select(p => (p.SlaveId, p.FunctionCode, p.Address, p.DataType, p.Transform.BitIndex)).ToHashSet();
            foreach (var point in points)
            {
                var dataType = point.FunctionCode is ModbusFunctionCode.ReadCoils or ModbusFunctionCode.ReadDiscreteInputs
                    ? RegisterDataType.Bool
                    : point.DataType;
                var transform = point.ToTransform();
                if (!keys.Add((point.SlaveId, point.FunctionCode, point.Address, dataType, transform.BitIndex)))
                {
                    continue;
                }

                Points.Add(CreateRow(point.SlaveId, point.Name, point.FunctionCode, point.Address, dataType, point.Tags, transform));
                RestoreSettings(Points[^1], point);
                added++;
            }

            SortPointsCore();
            RebuildVisiblePoints();
        }

        return added;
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
            var row = CreateRow(point.SlaveId, point.Name, point.FunctionCode, point.Address, dataType, point.Tags, point.ToTransform());
            RestoreSettings(row, point);
            Points.Add(row);
            SortPointsCore();
            RebuildVisiblePoints();
        }
    }

    // 换算之外的点位设置（录制、上下限）
    private static void RestoreSettings(MonitorPointRow row, MonitorPointConfig config)
    {
        row.IsRecorded = config.IsRecorded;
        row.SetLimits(config.LowLimit, config.HighLimit);
    }

    // 构造点位行并注入分组命令与保存回调
    private MonitorPointRow CreateRow(byte slaveId, string name, ModbusFunctionCode functionCode, ushort address, RegisterDataType dataType, IEnumerable<string>? userTags, PointValueTransform? transform)
        => new(ConnectionName, slaveId, name, functionCode, address, dataType, userTags, transform)
        {
            Owner = this,
            CanRecord = History is not null,
            ApplyTransformCommand = Page?.ApplyPointTransformCommand,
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

    // 取消轮询、摘除客户端引用，在后台等待循环结束并断开；界面线程立即返回
    private Task BeginShutdown()
    {
        var cancellation = _pollingCancellation;
        var loop = _pollingLoop;
        var client = _client;
        _pollingCancellation = null;
        _pollingLoop = null;
        _client = null;
        cancellation?.Cancel();
        return _pendingShutdown = ReleaseAsync(_pendingShutdown, PollingShutdown.ReleaseAsync(loop, cancellation, client));
    }

    private async Task ReleaseAsync(Task previous, Task next)
    {
        await previous;
        try
        {
            await next;
        }
        catch (Exception ex)
        {
            Serilog.Log.ForContext<MonitorGroupViewModel>().Warning(ex, "释放监控连接失败 连接={Connection}", ConnectionName);
        }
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
        var sorted = Points.OrderBy(p => p.FunctionCode).ThenBy(p => p.Address).ThenBy(p => p.SlaveId).ThenBy(p => p.Transform.BitIndex).ToList();
        Points.Clear();
        foreach (var row in sorted)
        {
            Points.Add(row);
        }
    }

    // 每周期按合并规划读取，结果调度回 UI 线程更新
    private Task RunPollingLoopAsync(IProtocolClient client, PollExecutor executor, int intervalMs, CancellationToken cancellationToken)
        => PollingLoop.RunAsync(
            intervalMs,
            async token =>
            {
                var results = await executor.ReadAsync(client, SnapshotPolledPoints(), SpecOf, token);
                Record(results);
                return results;
            },
            (results, elapsed) =>
            {
                foreach (var result in results)
                {
                    if (result.Error is not null)
                    {
                        result.Point.MarkReadFailed();
                    }
                    else
                    {
                        result.Point.Update(result.Value!);
                    }
                }

                StatusText = LangStrings.Format("Poll_LastRun", DateTime.Now.ToString("HH:mm:ss.fff"), elapsed);
            },
            action => Dispatcher.UIThread.Post(action),
            cancellationToken,
            new PollingCycleReporter(ConnectionName).Report);

    // 后台线程遍历前取快照，与 UI 线程的点位增删互斥；轮询筛选结果中的点位，录制点位即使被筛掉也继续采集
    private MonitorPointRow[] SnapshotPolledPoints()
    {
        lock (_pointsGate)
        {
            var visible = IsInFilter ? VisiblePoints.ToHashSet() : [];
            return Points.Where(p => visible.Contains(p) || (History is not null && p.IsRecorded)).ToArray();
        }
    }

    // 在轮询线程上入队，读取失败记空值，使记录数与周期对应
    private void Record(IReadOnlyList<PollResult<MonitorPointRow, PointValue>> results)
    {
        if (History is null)
        {
            return;
        }

        var time = DateTimeOffset.UtcNow;
        History.Record(results
            .Where(result => result.Point.IsRecorded)
            .Select(result =>
            {
                var row = result.Point;
                var transform = row.Transform;
                var series = new HistorySeries(
                    ConnectionName, row.SlaveId, row.FunctionCode, row.Address, row.DataType, transform.BitIndex, row.Name, transform.Unit);
                var value = result.Error is null ? transform.ToHistoryValue(row.DataType, result.Value!) : null;
                return new HistorySample(series, time, value);
            })
            .ToList());
    }

    private static PollPointSpec SpecOf(MonitorPointRow point) => point.Spec;

    #endregion
}
