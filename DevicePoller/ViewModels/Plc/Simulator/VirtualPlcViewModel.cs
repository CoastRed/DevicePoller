using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using DevicePoller.Localization;
using System.Collections.ObjectModel;
using System.Net.Sockets;
using DevicePoller.Core.Modbus.Simulator;
using DevicePoller.ViewModels.Base;

namespace DevicePoller.ViewModels.Plc;

/// <summary>
/// 虚拟 PLC 卡片：一个 Modbus TCP/RTU 从站服务实例（多实例并行）
/// 原始存储按“从站 × 四区”稀疏持久化；数据点位是存储之上的类型化视图；
/// 字序为 PLC 级，决定全部点位解码/编码时的字序；数据变更双向同步并触发工程保存
/// </summary>
public sealed partial class VirtualPlcViewModel : LocalizationAwareViewModelBase, IDisposable
{
    #region 字段与构造

    /// <summary>区类型下拉顺序（与监控页四区一致）</summary>
    public static IReadOnlyList<ModbusFunctionCode> AreaOptions { get; } =
    [
        ModbusFunctionCode.ReadCoils,
        ModbusFunctionCode.ReadDiscreteInputs,
        ModbusFunctionCode.ReadHoldingRegisters,
        ModbusFunctionCode.ReadInputRegisters,
    ];

    private readonly PlcSimulatorViewModel _page;
    private readonly SimulatedServerConfig _config;
    private readonly SimulatedPlcServer _server;
    private readonly Dictionary<(byte Unit, ModbusFunctionCode Area, RegisterDataType Type, int Address), SimulatorRegisterRow> _rowIndex = [];
    private readonly SimulatorPointScriptRuntimeBridge _scriptRuntime;
    private readonly Dictionary<SimulatorPointKey, decimal> _pointValues = [];
    private readonly object _scriptSaveSync = new();
    private SimulatorPointScriptEngine? _scriptEngine;
    private System.Threading.Timer? _scriptTimer;
    private System.Threading.Timer? _runtimeSaveTimer;
    private bool _runtimeSaveDirty;
    private long _lastRuntimeSaveAt;

    public VirtualPlcViewModel(PlcSimulatorViewModel page, SimulatedServerConfig config)
    {
        _page = page;
        _config = config;
        _server = new SimulatedPlcServer();
        _server.DataChanged += OnDataChanged;

        foreach (var unitId in config.Slaves.Select(s => s.UnitId)
                     .Concat(config.Points.Select(p => p.UnitId))
                     .Distinct())
        {
            EnsureStorage(unitId);
        }

        _scriptRuntime = new SimulatorPointScriptRuntimeBridge(this);
        RebuildRows();
        RefreshPointValueCache();
        StatusText = LangStrings.Get("Sim_Stopped");
    }

    #endregion

    #region 卡片头状态与启停

    /// <summary>虚拟 PLC 名称（创建后不可改）</summary>
    public string Name => _config.Name;

    /// <summary>所属页面（移动端寄存器页经它锁定目标 PLC 并进入添加点位表单）</summary>
    public PlcSimulatorViewModel Page => _page;

    /// <summary>标签列表</summary>
    public IReadOnlyList<string> Tags => _config.Tags;

    /// <summary>PLC 级数据顺序（供页面脚本按目标 PLC 编码）</summary>
    public RegisterWordOrder WordOrder => _config.WordOrder;

    /// <summary>字序说明（如 ABCD，卡片头展示）</summary>
    public string WordOrderDisplay => _config.WordOrder.ToString();

    /// <summary>是否为 TCP 协议</summary>
    public bool IsTcp => _config.Protocol == ModbusTransport.Tcp;

    /// <summary>是否运行中</summary>
    [ObservableProperty]
    public partial bool IsRunning { get; set; }

    /// <summary>卡片状态（驱动状态点颜色）</summary>
    [ObservableProperty]
    public partial VirtualPlcStatus StatusKind { get; set; } = VirtualPlcStatus.Stopped;

    /// <summary>脚本当前时间（应用默认取本机时间；测试可固定时间保证延迟确定性）</summary>
    public DateTimeOffset ScriptNow { get; set; } = DateTimeOffset.Now;

    /// <summary>状态文本</summary>
    [ObservableProperty]
    public partial string StatusText { get; set; }

    /// <summary>点位脚本运行状态或错误提示</summary>
    [ObservableProperty]
    public partial string? ScriptStatusText { get; set; }

    /// <summary>是否展开数据表格（收起后仅显示分组头）</summary>
    [ObservableProperty]
    public partial bool IsExpanded { get; set; } = true;

    /// <summary>切换展开/收起</summary>
    [RelayCommand]
    private void ToggleExpanded()
        => IsExpanded = !IsExpanded;

    /// <summary>语言热切换后刷新可还原的卡片状态文案</summary>
    internal void RefreshLocalization()
    {
        StatusText = StatusKind switch
        {
            VirtualPlcStatus.Running => _config.Protocol == ModbusTransport.Tcp
                ? LangStrings.Format("Sim_RunningTcp", _config.Host, _config.Port)
                : LangStrings.Format("Sim_RunningRtu", _config.PortName, _config.BaudRate),
            VirtualPlcStatus.Stopped => LangStrings.Get("Sim_Stopped"),
            _ => StatusText,
        };
    }

    protected override void OnCultureChangedCore() => RefreshLocalization();

    /// <summary>状态点颜色</summary>
    public Avalonia.Media.IBrush StatusBrush => StatusKind switch
    {
        VirtualPlcStatus.Running => Avalonia.Media.Brushes.Green,
        VirtualPlcStatus.Failed => Avalonia.Media.Brushes.OrangeRed,
        _ => Avalonia.Media.Brushes.Gray,
    };

    partial void OnStatusKindChanged(VirtualPlcStatus value)
        => OnPropertyChanged(nameof(StatusBrush));

    [RelayCommand]
    private Task StartAsync()
    {
        if (IsRunning)
        {
            return Task.CompletedTask;
        }

        try
        {
            if (_config.MaxResponsiveUnitId is < 1 or > 247)
            {
                StatusKind = VirtualPlcStatus.Failed;
                StatusText = LangStrings.Get("Sim_MaxUnitInvalid");
                return Task.CompletedTask;
            }

            if (_config.Protocol == ModbusTransport.Tcp)
            {
                var port = _config.Port;
                if (port is < 1 or > 65535)
                {
                    StatusKind = VirtualPlcStatus.Failed;
                    StatusText = LangStrings.Get("Sim_PortInvalid");
                    return Task.CompletedTask;
                }

                _server.StartTcp(port, _config.Host);
                IsRunning = true;
                StatusKind = VirtualPlcStatus.Running;
                StatusText = LangStrings.Format("Sim_RunningTcp", _config.Host, port);
            }
            else
            {
                _server.StartRtu(_config.PortName, _config.BaudRate, _config.Parity, _config.StopBits);
                IsRunning = true;
                StatusKind = VirtualPlcStatus.Running;
                StatusText = LangStrings.Format("Sim_RunningRtu", _config.PortName, _config.BaudRate);
            }

            ApplyPersistedValues();
            StartPointScripts();
        }
        catch (Exception ex)
        {
            Serilog.Log.ForContext<VirtualPlcViewModel>().Error(ex, "模拟器启动失败 PLC={Plc} TCP端口={Port} 串口={SerialPort}", Name, _config.Port, _config.PortName);
            StatusKind = VirtualPlcStatus.Failed;
            StatusText = ResolveStartFailureText(ex, _config);
        }

        _page.RefreshAggregates();
        return Task.CompletedTask;
    }

    /// <summary>启动失败文案：TCP 绑定 1024 以下端口被系统拒绝时给出改端口提示，其余沿用异常原文</summary>
    public static string ResolveStartFailureText(Exception ex, SimulatedServerConfig config)
        => config.Protocol == ModbusTransport.Tcp && config.Port is > 0 and < 1024 && IsAccessDenied(ex)
            ? LangStrings.Format("Sim_StartPortDenied", config.Port)
            : LangStrings.Format("Sim_StartFailed", ex.Message);

    // 沿内部异常链查找套接字"拒绝访问"（Linux 上为 EACCES，即 Permission denied）
    private static bool IsAccessDenied(Exception ex)
    {
        for (var current = ex; current is not null; current = current.InnerException)
        {
            if (current is SocketException { SocketErrorCode: SocketError.AccessDenied })
            {
                return true;
            }
        }

        return false;
    }

    [RelayCommand]
    private Task StopAsync()
    {
        if (!IsRunning)
        {
            return Task.CompletedTask;
        }

        _server.Stop();
        IsRunning = false;
        StatusKind = VirtualPlcStatus.Stopped;
        StatusText = LangStrings.Get("Sim_Stopped");
        _page.RefreshAggregates();
        return Task.CompletedTask;
    }

    #endregion

    #region 从站管理

    /// <summary>是否存在从站</summary>
    public bool HasSlaves => _config.Slaves.Count > 0;

    /// <summary>从站号输入（按编号删除从站）</summary>
    [ObservableProperty]
    public partial string NewSlaveIdText { get; set; } = "1";

    /// <summary>从站操作状态提示</summary>
    [ObservableProperty]
    public partial string? SlaveStatusText { get; set; }

    /// <summary>按输入删除从站（确认后级联删除其点位定义；原始存储随从站一并删除）</summary>
    [RelayCommand]
    private async Task RemoveSlaveAsync()
    {
        if (!byte.TryParse(NewSlaveIdText.Trim(), out var unitId)
            || !_config.Slaves.Any(s => s.UnitId == unitId))
        {
            SlaveStatusText = LangStrings.Get("Sim_NoSlave");
            return;
        }

        var confirmed = await _page.ConfirmAsync(
            LangStrings.Get("Sim_DeleteSlaveTitle"),
            LangStrings.Format("Sim_DeleteSlaveMessage", unitId));
        if (!confirmed)
        {
            return;
        }

        var slaveConfig = _config.Slaves.FirstOrDefault(s => s.UnitId == unitId);
        if (slaveConfig is not null)
        {
            _config.Slaves.Remove(slaveConfig);
            _config.Points.RemoveAll(p => p.UnitId == unitId);
        }

        _server.RemoveUnit(unitId);
        OnPropertyChanged(nameof(HasSlaves));
        RebuildRows();
        _page.RefreshWritePointOptions();
        SlaveStatusText = null;
        _page.RaiseProjectChanged();
        _page.RefreshAggregates();
    }

    /// <summary>删除整个虚拟 PLC（转发页面统一确认与级联删除）</summary>
    [RelayCommand]
    private Task RemoveSelfAsync() => _page.RemovePlcInternal(this);

    #endregion

    #region 数据点位管理

    /// <summary>寄存器/线圈数据行（全部从站汇总展示，每个持久化点位一行）</summary>
    public ObservableCollection<SimulatorRegisterRow> Rows { get; } = [];

    /// <summary>按类型化点位键查找数据行；同地址多类型时使用数据类型消歧</summary>
    public SimulatorRegisterRow? FindRegisterRow(byte unitId, ModbusFunctionCode area, RegisterDataType dataType, ushort address)
        => _rowIndex.TryGetValue((unitId, area, dataType, address), out var row) ? row : null;

    /// <summary>应用点位名称修改；按点位完整键定位，避免同地址多类型互相覆盖</summary>
    internal void ApplyPointName(SimulatorRegisterRow row, string name)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        var point = _config.Points.FirstOrDefault(p =>
            p.UnitId == row.SlaveId
            && p.FunctionCode == row.FunctionCode
            && p.DataType == row.DataType
            && p.Address == row.Address);
        if (point is null || string.Equals(point.Name, trimmed, StringComparison.Ordinal))
        {
            return;
        }

        point.Name = trimmed;
        _page.RefreshWritePointOptions();
        _page.RaiseProjectChanged();
    }

    /// <summary>获取从站原始值存储；不存在时创建并注册到运行服务</summary>
    private SimulatedSlaveStorageConfig EnsureStorage(byte unitId)
    {
        var slave = FindSlave(unitId);
        if (slave is not null)
        {
            return slave;
        }

        slave = new SimulatedSlaveStorageConfig { UnitId = unitId };
        _config.Slaves.Add(slave);
        _server.EnsureUnit(unitId);
        OnPropertyChanged(nameof(HasSlaves));
        return slave;
    }

    /// <summary>
    /// 向虚拟 PLC 批量添加持久化点位；任一重复或越界时整批拒绝。
    /// 同地址不同数据类型允许并存，共享从站原始值
    /// </summary>
    public string? TryAddPoints(byte unitId, ModbusFunctionCode area, RegisterDataType dataType, ushort start, ushort count, string name)
    {
        var isBitArea = area is ModbusFunctionCode.ReadCoils or ModbusFunctionCode.ReadDiscreteInputs;
        if (count < 1
            || (isBitArea && dataType != RegisterDataType.Bool)
            || (!isBitArea && dataType == RegisterDataType.Bool))
        {
            return LangStrings.Get("Sim_PointInvalid");
        }

        var block = RegisterDataTypeInfo.RegisterCount(dataType);
        var span = (long)count * block;
        if (span - 1 > ushort.MaxValue - start)
        {
            return LangStrings.Get("Sim_PointInvalid");
        }

        var points = new List<SimulatedPointConfig>();
        for (var i = 0; i < count; i++)
        {
            points.Add(new SimulatedPointConfig
            {
                UnitId = unitId,
                Name = string.IsNullOrWhiteSpace(name)
                    ? string.Empty
                    : count == 1 ? name.Trim() : $"{name.Trim()}-{i + 1}",
                FunctionCode = area,
                Address = (ushort)(start + (long)i * block),
                DataType = dataType,
            });
        }

        if (points.Any(point => _config.Points.Any(existing =>
                existing.UnitId == point.UnitId
                && existing.FunctionCode == point.FunctionCode
                && existing.DataType == point.DataType
                && existing.Address == point.Address)))
        {
            return LangStrings.Get("Sim_PointExists");
        }

        EnsureStorage(unitId);
        _config.Points.AddRange(points);
        RebuildRows();
        _page.RefreshWritePointOptions();
        _page.RaiseProjectChanged();
        return null;
    }

    /// <summary>带确认删除点位（移动端寄存器行"更多"入口）：确认后转调行上既有删除命令；运行中不执行</summary>
    [RelayCommand(CanExecute = nameof(CanRequestRemovePoint))]
    private async Task RequestRemovePointAsync(SimulatorRegisterRow? row)
    {
        if (row is null || IsRunning)
        {
            return;
        }

        var display = string.IsNullOrWhiteSpace(row.PointName)
            ? $"{PollPointRow.GetAreaDisplay(row.FunctionCode)} {row.Address}"
            : row.PointName;
        if (!await _page.ConfirmAsync(
                LangStrings.Get("Mobile_DeletePointTitle"),
                LangStrings.Format("Mobile_DeletePointMessage", display)))
        {
            return;
        }

        row.RemoveCommand.Execute(null);
    }

    private bool CanRequestRemovePoint(SimulatorRegisterRow? row) => row is not null && !IsRunning;

    /// <summary>删除点位定义；从站原始值保留，供后续补建同定义点位时恢复</summary>
    private void RemovePoint(SimulatedPointConfig point)
    {
        if (!_config.Points.Remove(point))
        {
            return;
        }

        RebuildRows();
        RemovePointValueCache(point);
        RebuildScriptEngine();
        _page.RefreshWritePointOptions();
        _page.RaiseProjectChanged();
    }

    #endregion
    #region 数据行写回与外部同步

    private SimulatedSlaveStorageConfig? FindSlave(byte unitId)
        => _config.Slaves.FirstOrDefault(s => s.UnitId == unitId);

    /// <summary>位区行编辑写回（从站级稀疏存储 + 运行缓冲）</summary>
    internal void ApplyBitValue(SimulatorRegisterRow row, bool value)
    {
        var oldValue = TryGetPointValue(row, out var previous) ? previous : 0m;
        WriteBitValue(row, value);
        UpdatePointValueCache(row);
        NotifyScriptValueChanged(row, oldValue);
        _page.RaiseProjectChanged();
    }

    /// <summary>位区脚本写入：由页面在批量完成后统一保存工程</summary>
    internal void WriteBitValue(SimulatorRegisterRow row, bool value)
    {
        var slave = FindSlave(row.SlaveId);
        if (slave is null)
        {
            return;
        }

        if (row.FunctionCode == ModbusFunctionCode.ReadCoils)
        {
            slave.CoilValues[row.Address] = value;
        }
        else
        {
            slave.DiscreteInputValues[row.Address] = value;
        }

        if (IsRunning)
        {
            try
            {
                if (row.FunctionCode == ModbusFunctionCode.ReadCoils)
                {
                    _server.WriteCoil(row.SlaveId, row.Address, value);
                }
                else
                {
                    _server.WriteDiscreteInput(row.SlaveId, row.Address, value);
                }
            }
            catch (InvalidOperationException)
            {
                // 运行状态刚切换时的竞态，忽略写缓冲失败
            }
        }

        RefreshRow(row);
    }
    /// <summary>
    /// 寄存器行编辑写回：按“字序 + 类型”解析文本并拆成原始字，
    /// 写入从站级稀疏存储与运行缓冲；非法或溢出时行内回退
    /// </summary>
    internal void ApplyTypedValue(SimulatorRegisterRow row, string text)
    {
        var oldValue = TryGetPointValue(row, out var previous) ? previous : 0m;
        var words = SimulatorTypedValue.Encode(text, _config.WordOrder, row.DataType);
        if (words is null)
        {
            // 非法输入：回退为当前解码值
            row.SetValues(row.BoolValue, DecodeRowText(row));
            return;
        }

        WriteTypedValue(row, words);
        UpdatePointValueCache(row);
        NotifyScriptValueChanged(row, oldValue);
        _page.RaiseProjectChanged();
    }

    /// <summary>寄存器脚本写入：由页面在批量完成后统一保存工程</summary>
    internal void WriteTypedValue(SimulatorRegisterRow row, ushort[] words)
    {
        var slave = FindSlave(row.SlaveId);
        if (slave is null)
        {
            return;
        }

        if (row.FunctionCode == ModbusFunctionCode.ReadHoldingRegisters)
        {
            for (var i = 0; i < words.Length; i++)
            {
                slave.HoldingRegisterValues[(ushort)(row.Address + i)] = words[i];
            }
        }
        else
        {
            for (var i = 0; i < words.Length; i++)
            {
                slave.InputRegisterValues[(ushort)(row.Address + i)] = words[i];
            }
        }

        if (IsRunning)
        {
            try
            {
                for (var i = 0; i < words.Length; i++)
                {
                    if (row.FunctionCode == ModbusFunctionCode.ReadHoldingRegisters)
                    {
                        _server.WriteRegister(row.SlaveId, (ushort)(row.Address + i), words[i]);
                    }
                    else
                    {
                        _server.WriteInputRegister(row.SlaveId, (ushort)(row.Address + i), words[i]);
                    }
                }
            }
            catch (InvalidOperationException)
            {
                // 运行状态刚切换时的竞态，忽略写缓冲失败
            }
        }

        RefreshRowsForArea(row.SlaveId, row.FunctionCode);
    }
    /// <summary>读取行当前解码文本（运行中读缓冲，停止时读稀疏存储）</summary>
    private string DecodeRowText(SimulatorRegisterRow row)
    {
        var slave = FindSlave(row.SlaveId);
        if (slave is null)
        {
            return "0";
        }

        var block = RegisterDataTypeInfo.RegisterCount(row.DataType);
        var words = new ushort[block];
        for (var i = 0; i < block; i++)
        {
            var address = (ushort)(row.Address + i);
            words[i] = IsRunning
                ? row.FunctionCode == ModbusFunctionCode.ReadInputRegisters
                    ? _server.ReadInputRegister(row.SlaveId, address)
                    : _server.ReadRegister(row.SlaveId, address)
                : row.FunctionCode == ModbusFunctionCode.ReadInputRegisters
                    ? slave.InputRegisterValues.TryGetValue(address, out var v) ? v : (ushort)0
                    : slave.HoldingRegisterValues.TryGetValue(address, out var v2) ? v2 : (ushort)0;
        }

        return SimulatorTypedValue.Decode(words, _config.WordOrder, row.DataType);
    }

    /// <summary>主站写入后：更新从站级稀疏存储并刷新同区相关行</summary>
    private void OnDataChanged(byte unitId, ModbusFunctionCode area, IReadOnlyList<int> addresses)
        => Dispatcher.UIThread.Post(() => SyncExternalValues(unitId, area, addresses));

    private void SyncExternalValues(byte unitId, ModbusFunctionCode area, IReadOnlyList<int> addresses)
    {
        if (!_server.IsRunning)
        {
            return;
        }

        var slave = FindSlave(unitId);
        if (slave is null)
        {
            return;
        }

        foreach (var address in addresses)
        {
            var addr = (ushort)address;
            if (area == ModbusFunctionCode.ReadCoils)
            {
                slave.CoilValues[addr] = _server.ReadCoil(unitId, addr);
            }
            else if (area == ModbusFunctionCode.ReadHoldingRegisters)
            {
                slave.HoldingRegisterValues[addr] = _server.ReadRegister(unitId, addr);
            }
        }

        RefreshRowsForArea(unitId, area);
        NotifyExternalPointChanges(unitId, area);
        _page.RaiseProjectChanged();
    }

    /// <summary>刷新同从站同区的全部行（按各自类型重新解码）</summary>
    private void RefreshRowsForArea(byte unitId, ModbusFunctionCode area)
    {
        foreach (var kv in _rowIndex)
        {
            if (kv.Key.Unit == unitId && kv.Key.Area == area)
            {
                RefreshRow(kv.Value);
            }
        }
    }

    private void RefreshRow(SimulatorRegisterRow row)
    {
        if (row.IsBit)
        {
            var value = ReadBit(row);
            row.SetValues(value, value ? "1" : "0");
        }
        else
        {
            row.SetValues(false, DecodeRowText(row));
        }
    }

    private bool ReadBit(SimulatorRegisterRow row)
    {
        if (IsRunning)
        {
            return row.FunctionCode == ModbusFunctionCode.ReadCoils
                ? _server.ReadCoil(row.SlaveId, row.Address)
                : _server.ReadDiscreteInput(row.SlaveId, row.Address);
        }

        var slave = FindSlave(row.SlaveId);
        if (slave is null)
        {
            return false;
        }

        return row.FunctionCode == ModbusFunctionCode.ReadCoils
            ? slave.CoilValues.TryGetValue(row.Address, out var v) && v
            : slave.DiscreteInputValues.TryGetValue(row.Address, out var v2) && v2;
    }

    /// <summary>启动后把从站级稀疏存储写入运行缓冲</summary>
    private void ApplyPersistedValues()
    {
        foreach (var slave in _config.Slaves)
        {
            foreach (var kv in slave.CoilValues)
            {
                _server.WriteCoil(slave.UnitId, kv.Key, kv.Value);
            }

            foreach (var kv in slave.DiscreteInputValues)
            {
                _server.WriteDiscreteInput(slave.UnitId, kv.Key, kv.Value);
            }

            foreach (var kv in slave.InputRegisterValues)
            {
                _server.WriteInputRegister(slave.UnitId, kv.Key, kv.Value);
            }

            foreach (var kv in slave.HoldingRegisterValues)
            {
                _server.WriteRegister(slave.UnitId, kv.Key, kv.Value);
            }
        }
    }

    #endregion

    #region 点位脚本运行

    /// <summary>启动随机变化与延迟动作节拍</summary>
    private void StartPointScripts()
    {
        ScriptStatusText = null;
        ScriptNow = DateTimeOffset.Now;
        RefreshPointValueCache();
        RebuildScriptEngine();
        _scriptEngine?.Start(DateTimeOffset.Now);
        if (_scriptTimer is null)
        {
            _scriptTimer = new System.Threading.Timer(
                _ => Dispatcher.UIThread.Post(() => TickPointScripts()),
                null,
                TimeSpan.FromMilliseconds(50),
                TimeSpan.FromMilliseconds(50));
        }
        else
        {
            _scriptTimer.Change(TimeSpan.Zero, TimeSpan.FromMilliseconds(50));
        }
    }

    /// <summary>停止脚本运行时并取消待执行动作</summary>
    private void StopPointScripts()
    {
        _scriptTimer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _scriptEngine?.Stop();
        lock (_scriptSaveSync)
        {
            if (_runtimeSaveDirty)
            {
                _runtimeSaveDirty = false;
                _page.RaiseProjectChanged();
            }
        }
    }

    /// <summary>点位脚本配置或点位集合变化后立即重建运行时</summary>
    public void RefreshPointScripts()
    {
        RefreshPointValueCache();
        RebuildScriptEngine();
        ScriptNow = DateTimeOffset.Now;
        if (IsRunning)
        {
            _scriptEngine?.Start(ScriptNow);
        }
    }

    /// <summary>处理脚本到期动作；测试可直接传入时间</summary>
    public void TickPointScripts(DateTimeOffset? now = null)
    {
        ScriptNow = now ?? DateTimeOffset.Now;
        _scriptEngine?.Tick(now ?? DateTimeOffset.Now);
    }

    /// <summary>按当前点位配置重建脚本引擎；规则编辑、点位增删后立即生效</summary>
    private void RebuildScriptEngine()
    {
        var definitions = _config.Points
            .Where(point => point.Script is not null)
            .Select(point => new SimulatedPointScriptDefinition(GetPointKey(point), point.Script!) { Name = point.Name });
        var engine = new SimulatorPointScriptEngine(_scriptRuntime, definitions);
        engine.ScriptValueChanged += OnScriptValueChanged;
        _scriptEngine = engine;
    }

    /// <summary>脚本写入目标变化后继续触发目标点位自身规则</summary>
    private void OnScriptValueChanged(SimulatorPointKey key, decimal oldValue, decimal newValue, int depth)
    {
        _pointValues[key] = newValue;
        _scriptEngine?.HandleValueChanged(key, oldValue, newValue, ScriptNow, depth);
    }

    /// <summary>人工或一键脚本写入后触发源点位规则</summary>
    private void NotifyScriptValueChanged(SimulatorRegisterRow row, decimal oldValue, int depth = 0)
    {
        var key = GetPointKey(row);
        if (!TryGetPointValue(row, out var newValue) || oldValue == newValue)
        {
            return;
        }

        _pointValues[key] = newValue;
        _scriptEngine?.HandleValueChanged(key, oldValue, newValue, ScriptNow, depth);
    }

    /// <summary>主站写入原始区后，比较受影响点位缓存并触发规则</summary>
    private void NotifyExternalPointChanges(byte unitId, ModbusFunctionCode area)
    {
        foreach (var kv in _rowIndex)
        {
            if (kv.Key.Unit != unitId || kv.Key.Area != area)
            {
                continue;
            }

            var row = kv.Value;
            var key = GetPointKey(row);
            var oldValue = _pointValues.TryGetValue(key, out var cached) ? cached : 0m;
            if (TryGetPointValue(row, out var newValue) && oldValue != newValue)
            {
                _pointValues[key] = newValue;
                _scriptEngine?.HandleValueChanged(key, oldValue, newValue, ScriptNow, 0);
            }
        }
    }

    /// <summary>初始化点位值缓存，主站写入变化比较依赖该缓存</summary>
    private void RefreshPointValueCache()
    {
        _pointValues.Clear();
        foreach (var row in Rows)
        {
            _pointValues[GetPointKey(row)] = TryGetPointValue(row, out var value) ? value : 0m;
        }
    }

    private void UpdatePointValueCache(SimulatorRegisterRow row)
    {
        if (TryGetPointValue(row, out var value))
        {
            _pointValues[GetPointKey(row)] = value;
        }
    }

    private void RemovePointValueCache(SimulatedPointConfig point)
        => _pointValues.Remove(GetPointKey(point.UnitId, point.FunctionCode, point.DataType, point.Address));

    /// <summary>一键脚本写入位区并立即触发目标点位的规则</summary>
    internal void ApplyScriptValue(SimulatorRegisterRow row, bool value)
    {
        var oldValue = TryGetPointValue(row, out var previous) ? previous : 0m;
        WriteBitValue(row, value);
        UpdatePointValueCache(row);
        NotifyScriptValueChanged(row, oldValue);
    }

    /// <summary>一键脚本写入寄存器并立即触发目标点位的规则</summary>
    internal void ApplyScriptValue(SimulatorRegisterRow row, ushort[] words)
    {
        var oldValue = TryGetPointValue(row, out var previous) ? previous : 0m;
        WriteTypedValue(row, words);
        UpdatePointValueCache(row);
        NotifyScriptValueChanged(row, oldValue);
    }

    private static SimulatorPointKey GetPointKey(
        byte unitId,
        ModbusFunctionCode functionCode,
        RegisterDataType dataType,
        ushort address)
        => new(unitId, functionCode, dataType, address);

    private static SimulatorPointKey GetPointKey(SimulatedPointConfig point)
        => GetPointKey(point.UnitId, point.FunctionCode, point.DataType, point.Address);

    private static SimulatorPointKey GetPointKey(SimulatorRegisterRow row)
        => GetPointKey(row.SlaveId, row.FunctionCode, row.DataType, row.Address);

    /// <summary>读取点位类型化数值；Bool 映射为 0/1</summary>
    private bool TryGetPointValue(SimulatorRegisterRow row, out decimal value)
    {
        value = 0m;
        if (row.IsBit)
        {
            value = ReadBit(row) ? 1m : 0m;
            return true;
        }

        return TryParseTypedNumber(DecodeRowText(row), row.DataType, out value);
    }

    /// <summary>校验 decimal 值能否按点位类型写入</summary>
    private bool TryEncodePointValue(SimulatorRegisterRow row, decimal value)
    {
        if (row.IsBit)
        {
            return value is 0m or 1m;
        }

        return SimulatorTypedValue.Encode(value, _config.WordOrder, row.DataType) is not null;
    }

    /// <summary>写入 decimal 值；目标点位存在且值合法才写入</summary>
    private bool TryWritePointValue(SimulatorPointKey key, decimal value)
    {
        var row = FindRegisterRow(key.Unit, key.FunctionCode, key.DataType, key.Address);
        if (row is null || !TryEncodePointValue(row, value))
        {
            return false;
        }

        if (row.IsBit)
        {
            WriteBitValue(row, value == 1m);
        }
        else
        {
            WriteTypedValue(row, SimulatorTypedValue.Encode(value, _config.WordOrder, row.DataType)!);
        }

        UpdatePointValueCache(row);
        return true;
    }

    /// <summary>脚本值变化按 1 秒节流保存，避免高频随机变化反复写工程文件</summary>
    private void RaiseScriptChanged()
    {
        lock (_scriptSaveSync)
        {
            var elapsed = Environment.TickCount64 - _lastRuntimeSaveAt;
            if (elapsed >= 1000)
            {
                _runtimeSaveDirty = false;
                _lastRuntimeSaveAt = Environment.TickCount64;
                _page.RaiseProjectChanged();
                return;
            }

            _runtimeSaveDirty = true;
            var delay = (int)Math.Max(1, 1000 - elapsed);
            if (_runtimeSaveTimer is not null)
            {
                _runtimeSaveTimer.Change(TimeSpan.FromMilliseconds(delay), Timeout.InfiniteTimeSpan);
                return;
            }

            _runtimeSaveTimer = new System.Threading.Timer(
                _ =>
                {
                    bool save;
                    lock (_scriptSaveSync)
                    {
                        save = _runtimeSaveDirty;
                        if (save)
                        {
                            _runtimeSaveDirty = false;
                            _lastRuntimeSaveAt = Environment.TickCount64;
                        }
                    }

                    if (save)
                    {
                        Dispatcher.UIThread.Post(_page.RaiseProjectChanged);
                    }
                },
                null,
                TimeSpan.FromMilliseconds(delay),
                Timeout.InfiniteTimeSpan);
        }
    }

    private static bool TryParseTypedNumber(string? text, RegisterDataType type, out decimal value)
    {
        value = 0m;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        try
        {
            if (type == RegisterDataType.Bool)
            {
                switch (text.Trim().ToLowerInvariant())
                {
                    case "0":
                    case "false":
                        value = 0m;
                        return true;
                    case "1":
                    case "true":
                        value = 1m;
                        return true;
                    default:
                        return false;
                }
            }

            value = type switch
            {
                RegisterDataType.Int16 => short.Parse(text, System.Globalization.CultureInfo.InvariantCulture),
                RegisterDataType.UInt16 => ushort.Parse(text, System.Globalization.CultureInfo.InvariantCulture),
                RegisterDataType.Int32 => int.Parse(text, System.Globalization.CultureInfo.InvariantCulture),
                RegisterDataType.UInt32 => uint.Parse(text, System.Globalization.CultureInfo.InvariantCulture),
                RegisterDataType.Int64 => long.Parse(text, System.Globalization.CultureInfo.InvariantCulture),
                RegisterDataType.UInt64 => ulong.Parse(text, System.Globalization.CultureInfo.InvariantCulture),
                _ => decimal.Parse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture),
            };
            return true;
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException)
        {
            return false;
        }
    }

    private sealed class SimulatorPointScriptRuntimeBridge(VirtualPlcViewModel owner) : ISimulatorPointScriptRuntime
    {
        public bool IsRunning => owner.IsRunning;

        public bool TryGetPoint(SimulatorPointKey key, out SimulatorScriptPointSnapshot point)
        {
            point = new SimulatorScriptPointSnapshot(key, 0m);
            var row = owner.FindRegisterRow(key.Unit, key.FunctionCode, key.DataType, key.Address);
            if (row is null || !owner.TryGetPointValue(row, out var value))
            {
                return false;
            }

            point = new SimulatorScriptPointSnapshot(key, value);
            return true;
        }

        public bool CanWritePoint(SimulatorPointKey key, decimal value)
        {
            var row = owner.FindRegisterRow(key.Unit, key.FunctionCode, key.DataType, key.Address);
            return row is not null && owner.TryEncodePointValue(row, value);
        }

        public bool TryWritePoint(SimulatorPointKey key, decimal value, out decimal oldValue, out decimal newValue)
        {
            oldValue = 0m;
            newValue = 0m;
            var row = owner.FindRegisterRow(key.Unit, key.FunctionCode, key.DataType, key.Address);
            if (row is null
                || !owner.TryEncodePointValue(row, value)
                || !owner.TryGetPointValue(row, out oldValue))
            {
                return false;
            }

            if (!owner.TryWritePointValue(key, value) || !owner.TryGetPointValue(row, out newValue))
            {
                return false;
            }

            return true;
        }

        public void ReportFailure(string message)
        {
            if (!string.Equals(owner.ScriptStatusText, message, StringComparison.Ordinal))
            {
                owner.ScriptStatusText = message;
            }
        }

        public void RaiseChanged() => owner.RaiseScriptChanged();
    }

    #endregion
    #region 展示重建

    private void RebuildRows()
    {
        Rows.Clear();
        _rowIndex.Clear();
        var areaOrder = AreaOptions.Select((area, index) => (area, index)).ToDictionary(x => x.area, x => x.index);
        foreach (var point in _config.Points
                     .OrderBy(p => p.UnitId)
                     .ThenBy(p => areaOrder[p.FunctionCode])
                     .ThenBy(p => p.Address)
                     .ThenBy(p => p.DataType))
        {
            var slave = EnsureStorage(point.UnitId);
            var row = CreateRow(slave, point);
            Rows.Add(row);
            _rowIndex[(point.UnitId, point.FunctionCode, point.DataType, point.Address)] = row;
        }
    }

    private SimulatorRegisterRow CreateRow(SimulatedSlaveStorageConfig slave, SimulatedPointConfig point)
    {
        var isBit = point.FunctionCode is ModbusFunctionCode.ReadCoils or ModbusFunctionCode.ReadDiscreteInputs;
        if (isBit)
        {
            var boolValue = IsRunning
                ? point.FunctionCode == ModbusFunctionCode.ReadCoils
                    ? _server.ReadCoil(slave.UnitId, point.Address)
                    : _server.ReadDiscreteInput(slave.UnitId, point.Address)
                : point.FunctionCode == ModbusFunctionCode.ReadCoils
                    ? slave.CoilValues.TryGetValue(point.Address, out var v) && v
                    : slave.DiscreteInputValues.TryGetValue(point.Address, out var v2) && v2;
            SimulatorRegisterRow? row = null;
            row = new SimulatorRegisterRow(
                this,
                slave.UnitId,
                point.FunctionCode,
                RegisterDataType.Bool,
                point.Address,
                point.Name,
                boolValue,
                boolValue ? "1" : "0",
                () => RemovePoint(point),
                () => _page.OpenPointScriptCommand.Execute(row!));
            return row!;
        }

        var words = new ushort[RegisterDataTypeInfo.RegisterCount(point.DataType)];
        for (var i = 0; i < words.Length; i++)
        {
            var address = (ushort)(point.Address + i);
            words[i] = IsRunning
                ? point.FunctionCode == ModbusFunctionCode.ReadInputRegisters
                    ? _server.ReadInputRegister(slave.UnitId, address)
                    : _server.ReadRegister(slave.UnitId, address)
                : point.FunctionCode == ModbusFunctionCode.ReadInputRegisters
                    ? slave.InputRegisterValues.TryGetValue(address, out var v) ? v : (ushort)0
                    : slave.HoldingRegisterValues.TryGetValue(address, out var v2) ? v2 : (ushort)0;
        }

        var text = SimulatorTypedValue.Decode(words, _config.WordOrder, point.DataType);
        SimulatorRegisterRow? createdRow = null;
        createdRow = new SimulatorRegisterRow(
            this,
            slave.UnitId,
            point.FunctionCode,
            point.DataType,
            point.Address,
            point.Name,
            false,
            text,
            () => RemovePoint(point),
            () => _page.OpenPointScriptCommand.Execute(createdRow!));
        return createdRow!;
    }

    #endregion
    #region 导出与生命周期

    /// <summary>导出当前卡片配置（直接返回被持续更新的配置对象）</summary>
    public SimulatedServerConfig ExportConfig() => _config;

    public override void Dispose()
    {
        StopPointScripts();
        _server.DataChanged -= OnDataChanged;
        _server.Dispose();
        base.Dispose();
    }

    #endregion
}
