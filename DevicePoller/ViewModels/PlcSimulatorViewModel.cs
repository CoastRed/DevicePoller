using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using DevicePoller.Localization;
using DevicePoller.Services;

namespace DevicePoller.ViewModels;

/// <summary>数据区段标签片（一个从站的一个区段，可删除）</summary>
public sealed class SimulatorSegmentChip : ViewModelBase
{
    /// <summary>所属从站号</summary>
    public byte UnitId { get; }

    /// <summary>区类型（四个读功能码之一）</summary>
    public ModbusFunctionCode FunctionCode { get; }

    /// <summary>起始地址</summary>
    public ushort Start { get; }

    /// <summary>数量</summary>
    public ushort Count { get; }

    /// <summary>展示文本：从站 1 · 03 读保持寄存器 0-9</summary>
    public string Display { get; }

    /// <summary>删除自身命令（由所属虚拟 PLC 注入删除逻辑）</summary>
    public RelayCommand RemoveCommand { get; }

    public SimulatorSegmentChip(
        byte unitId,
        ModbusFunctionCode functionCode,
        ushort start,
        ushort count,
        string display,
        Action remove)
    {
        UnitId = unitId;
        FunctionCode = functionCode;
        Start = start;
        Count = count;
        Display = display;
        RemoveCommand = new RelayCommand(remove);
    }
}

/// <summary>寄存器/线圈数据行：界面编辑写回配置与运行缓冲</summary>
public sealed partial class SimulatorRegisterRow : ViewModelBase
{
    private readonly VirtualPlcViewModel _owner;
    private bool _suppressChanged;

    /// <summary>从站号</summary>
    public byte SlaveId { get; }

    /// <summary>区类型（四个读功能码之一）</summary>
    public ModbusFunctionCode FunctionCode { get; }

    /// <summary>地址（0 基）</summary>
    public ushort Address { get; }

    /// <summary>是否为线圈/离散输入（布尔编辑）</summary>
    public bool IsCoil => FunctionCode is ModbusFunctionCode.ReadCoils or ModbusFunctionCode.ReadDiscreteInputs;

    /// <summary>布尔值（线圈/离散输入行使用）</summary>
    [ObservableProperty]
    public partial bool BoolValue { get; set; }

    /// <summary>寄存器值文本（寄存器行使用，0-65535 十进制）</summary>
    [ObservableProperty]
    public partial string ValueText { get; set; }

    public SimulatorRegisterRow(VirtualPlcViewModel owner, byte slaveId, ModbusFunctionCode functionCode, ushort address, bool boolValue, ushort registerValue)
    {
        _owner = owner;
        SlaveId = slaveId;
        FunctionCode = functionCode;
        Address = address;
        _suppressChanged = true;
        BoolValue = boolValue;
        ValueText = registerValue.ToString();
        _suppressChanged = false;
    }

    partial void OnBoolValueChanged(bool value)
    {
        if (!_suppressChanged)
        {
            _owner.ApplyCoilValue(this, value);
        }
    }

    partial void OnValueTextChanged(string value)
    {
        if (_suppressChanged)
        {
            return;
        }

        if (ushort.TryParse(value, out var parsed))
        {
            _owner.ApplyRegisterValue(this, parsed);
        }
    }
    /// <summary>外部（主站写入/重建）更新显示，不触发写回</summary>
    public void SetValues(bool boolValue, ushort registerValue)
    {
        _suppressChanged = true;
        BoolValue = boolValue;
        ValueText = registerValue.ToString();
        _suppressChanged = false;
    }

}

/// <summary>
/// 虚拟 PLC 卡片：一个 Modbus TCP/RTU 从站服务实例（多实例并行）
/// 持有对应 SimulatedPlcServer 与配置，区段/从站/数据变更双向同步并触发工程保存
/// </summary>
public sealed partial class VirtualPlcViewModel : ViewModelBase, IDisposable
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
    private readonly Dictionary<(byte Unit, ModbusFunctionCode Area, int Address), SimulatorRegisterRow> _rowIndex = [];

    public VirtualPlcViewModel(PlcSimulatorViewModel page, SimulatedServerConfig config)
    {
        _page = page;
        _config = config;
        _server = new SimulatedPlcServer();
        _server.SegmentAutoAdded += OnSegmentAutoAdded;
        _server.DataChanged += OnDataChanged;
        PortText = config.Port.ToString();

        foreach (var slave in config.Slaves)
        {
            _server.EnsureUnit(slave.UnitId);
        }

        RebuildChips();
        RebuildRows();
        StatusText = Strings.Get("Sim_Stopped");
    }

    #endregion

    #region 卡片头状态与启停

    /// <summary>虚拟 PLC 名称（创建后不可改）</summary>
    public string Name => _config.Name;

    /// <summary>标签列表</summary>
    public IReadOnlyList<string> Tags => _config.Tags;

    /// <summary>是否为 TCP 协议（决定卡片端口编辑框显隐与启动分支）</summary>
    public bool IsTcp => _config.Protocol == ModbusTransport.Tcp;

    /// <summary>端口文本（停止状态可改，启动校验后生效）</summary>
    [ObservableProperty]
    public partial string PortText { get; set; }

    /// <summary>是否运行中</summary>
    [ObservableProperty]
    public partial bool IsRunning { get; set; }

    /// <summary>卡片状态（驱动状态点颜色）</summary>
    [ObservableProperty]
    public partial VirtualPlcStatus StatusKind { get; set; } = VirtualPlcStatus.Stopped;

    /// <summary>状态文本</summary>
    [ObservableProperty]
    public partial string StatusText { get; set; }

    /// <summary>状态点颜色</summary>
    public Avalonia.Media.IBrush StatusBrush => StatusKind switch
    {
        VirtualPlcStatus.Running => Avalonia.Media.Brushes.Green,
        VirtualPlcStatus.Failed => Avalonia.Media.Brushes.OrangeRed,
        _ => Avalonia.Media.Brushes.Gray,
    };

    partial void OnStatusKindChanged(VirtualPlcStatus value)
        => OnPropertyChanged(nameof(StatusBrush));

    partial void OnPortTextChanged(string value)
    {
        if (int.TryParse(value, out var port) && port is >= 1 and <= 65535 && port != _config.Port)
        {
            _config.Port = port;
            _page.RaiseProjectChanged();
        }
    }

    [RelayCommand]
    private Task StartAsync()
    {
        if (IsRunning)
        {
            return Task.CompletedTask;
        }

        try
        {
            if (_config.Protocol == ModbusTransport.Tcp)
            {
                var port = _config.Port;
                if (port is < 1 or > 65535)
                {
                    StatusKind = VirtualPlcStatus.Failed;
                    StatusText = Strings.Get("Sim_PortInvalid");
                    return Task.CompletedTask;
                }

                _server.StartTcp(port, _config.Host);
                IsRunning = true;
                StatusKind = VirtualPlcStatus.Running;
                StatusText = Strings.Format("Sim_RunningTcp", _config.Host, port);
            }
            else
            {
                _server.StartRtu(_config.PortName, _config.BaudRate, _config.Parity, _config.StopBits);
                IsRunning = true;
                StatusKind = VirtualPlcStatus.Running;
                StatusText = Strings.Format("Sim_RunningRtu", _config.PortName, _config.BaudRate);
            }

            ApplyPersistedValues();
        }
        catch (Exception ex)
        {
            StatusKind = VirtualPlcStatus.Failed;
            StatusText = Strings.Format("Sim_StartFailed", ex.Message);
        }

        _page.RefreshAggregates();
        return Task.CompletedTask;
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
        StatusText = Strings.Get("Sim_Stopped");
        _page.RefreshAggregates();
        return Task.CompletedTask;
    }

    #endregion

    #region 从站管理

    /// <summary>是否存在从站</summary>
    public bool HasSlaves => _config.Slaves.Count > 0;

    /// <summary>从站号输入（添加/删除从站共用；留空时添加自动取最小未占用号）</summary>
    [ObservableProperty]
    public partial string NewSlaveIdText { get; set; } = "1";

    /// <summary>从站操作状态提示</summary>
    [ObservableProperty]
    public partial string? SlaveStatusText { get; set; }

    /// <summary>按输入添加从站（1-247，PLC 内唯一；留空自动取最小未占用号）</summary>
    [RelayCommand]
    private Task AddSlaveAsync()
    {
        var input = NewSlaveIdText.Trim();
        if (input.Length == 0)
        {
            var used = _config.Slaves.Select(s => s.UnitId).ToHashSet();
            byte autoId = 1;
            while (used.Contains(autoId))
            {
                autoId++;
            }

            return AddSlaveCore(autoId);
        }

        if (!byte.TryParse(input, out var unitId) || unitId is < 1 or > 247)
        {
            SlaveStatusText = Strings.Get("Sim_SlaveInvalid");
            return Task.CompletedTask;
        }

        if (_config.Slaves.Any(s => s.UnitId == unitId))
        {
            SlaveStatusText = Strings.Get("Sim_SlaveExists");
            return Task.CompletedTask;
        }

        return AddSlaveCore(unitId);
    }

    private Task AddSlaveCore(byte unitId)
    {
        _config.Slaves.Add(new SimulatedSlaveConfig { UnitId = unitId });
        _server.EnsureUnit(unitId);
        OnPropertyChanged(nameof(HasSlaves));
        SlaveStatusText = null;
        NewSlaveIdText = unitId.ToString();
        SyncMirror(unitId);
        _page.RaiseProjectChanged();
        _page.RefreshAggregates();
        return Task.CompletedTask;
    }

    /// <summary>按输入删除从站（确认后级联删除其区段与数据）</summary>
    [RelayCommand]
    private async Task RemoveSlaveAsync()
    {
        if (!byte.TryParse(NewSlaveIdText.Trim(), out var unitId)
            || !_config.Slaves.Any(s => s.UnitId == unitId))
        {
            SlaveStatusText = Strings.Get("Sim_NoSlave");
            return;
        }

        var confirmed = await _page.ConfirmAsync(
            Strings.Get("Sim_DeleteSlaveTitle"),
            Strings.Format("Sim_DeleteSlaveMessage", unitId));
        if (!confirmed)
        {
            return;
        }

        var slaveConfig = _config.Slaves.FirstOrDefault(s => s.UnitId == unitId);
        if (slaveConfig is not null)
        {
            _config.Slaves.Remove(slaveConfig);
        }

        _server.RemoveUnit(unitId);
        OnPropertyChanged(nameof(HasSlaves));
        RebuildChips();
        RebuildRows();
        SlaveStatusText = null;
        _page.RaiseProjectChanged();
        _page.RefreshAggregates();
    }

    /// <summary>删除整个虚拟 PLC（转发页面统一确认与级联删除）</summary>
    [RelayCommand]
    private Task RemoveSelfAsync() => _page.RemovePlcInternal(this);
    #endregion

    #region 数据区段管理

    /// <summary>区段标签片（全部从站汇总展示）</summary>
    public ObservableCollection<SimulatorSegmentChip> Segments { get; } = [];

    /// <summary>寄存器数据行（全部从站汇总展示）</summary>
    public ObservableCollection<SimulatorRegisterRow> Rows { get; } = [];

    /// <summary>区类型下拉索引</summary>
    [ObservableProperty]
    public partial int SelectedAreaIndex { get; set; }

    /// <summary>新建区段目标从站号文本</summary>
    [ObservableProperty]
    public partial string NewSegmentSlaveIdText { get; set; } = "1";

    /// <summary>新建区段起始地址文本</summary>
    [ObservableProperty]
    public partial string NewSegmentStart { get; set; } = string.Empty;

    /// <summary>新建区段数量文本</summary>
    [ObservableProperty]
    public partial string NewSegmentCount { get; set; } = string.Empty;

    /// <summary>区段操作状态提示</summary>
    [ObservableProperty]
    public partial string? SegmentStatusText { get; set; }

    /// <summary>添加数据区段（同从站同类型内不允许重叠）</summary>
    [RelayCommand]
    private void AddSegment()
    {
        if (!byte.TryParse(NewSegmentSlaveIdText.Trim(), out var segmentUnitId)
            || !_config.Slaves.Any(s => s.UnitId == segmentUnitId))
        {
            SegmentStatusText = Strings.Get("Sim_NoSlave");
            return;
        }

        var startOk = ushort.TryParse(NewSegmentStart, out var start);
        var countOk = ushort.TryParse(NewSegmentCount, out var count);
        if (!startOk || !countOk || !SimulatorSegments.IsValid(start, count))
        {
            SegmentStatusText = Strings.Get("Sim_SegmentInvalid");
            return;
        }

        var area = AreaOptions[Math.Clamp(SelectedAreaIndex, 0, AreaOptions.Count - 1)];
        var slaveConfig = _config.Slaves.First(s => s.UnitId == segmentUnitId);
        var candidate = SegmentRange.FromCount(start, count);
        var existing = slaveConfig.Segments
            .Where(s => s.FunctionCode == area)
            .Select(s => SegmentRange.FromCount(s.Start, s.Count));
        if (SimulatorSegments.AnyOverlap(existing, candidate))
        {
            SegmentStatusText = Strings.Get("Sim_SegmentOverlap");
            return;
        }

        slaveConfig.Segments.Add(new SimulatedSegmentConfig
        {
            FunctionCode = area,
            Start = start,
            Count = count,
        });
        SyncMirror(segmentUnitId);
        RebuildChips();
        RebuildRows();
        SegmentStatusText = null;
        _page.RaiseProjectChanged();
    }

    /// <summary>删除区段（不确认；已编辑值一并丢弃）</summary>
    private void RemoveSegment(SimulatorSegmentChip chip)
    {
        var slaveConfig = _config.Slaves.FirstOrDefault(s => s.UnitId == chip.UnitId);
        if (slaveConfig is null)
        {
            return;
        }

        var segment = slaveConfig.Segments.FirstOrDefault(s =>
            s.FunctionCode == chip.FunctionCode && s.Start == chip.Start && s.Count == chip.Count);
        if (segment is null)
        {
            return;
        }

        slaveConfig.Segments.Remove(segment);
        SyncMirror(chip.UnitId);
        RebuildChips();
        RebuildRows();
        _page.RaiseProjectChanged();
    }

    private void SyncMirror(byte unitId)
    {
        var slaveConfig = _config.Slaves.FirstOrDefault(s => s.UnitId == unitId);
        if (slaveConfig is null)
        {
            return;
        }

        foreach (var area in AreaOptions)
        {
            _server.SetSegments(
                unitId,
                area,
                slaveConfig.Segments
                    .Where(s => s.FunctionCode == area)
                    .Select(s => SegmentRange.FromCount(s.Start, s.Count)));
        }
    }

    #endregion

    #region 数据行写回与外部同步

    /// <summary>界面编辑布尔值写回（配置持久化 + 运行缓冲）</summary>
    internal void ApplyCoilValue(SimulatorRegisterRow row, bool value)
    {
        var segment = FindSegment(row.SlaveId, row.FunctionCode, row.Address);
        segment?.CoilValues[row.Address] = value;
        if (IsRunning)
        {
            try
            {
                _server.WriteCoil(row.SlaveId, row.Address, value);
            }
            catch (InvalidOperationException)
            {
                // 运行状态刚切换时的竞态，忽略写缓冲失败
            }
        }

        _page.RaiseProjectChanged();
    }

    /// <summary>界面编辑寄存器值写回（配置持久化 + 运行缓冲）</summary>
    internal void ApplyRegisterValue(SimulatorRegisterRow row, ushort value)
    {
        var segment = FindSegment(row.SlaveId, row.FunctionCode, row.Address);
        segment?.RegisterValues[row.Address] = value;
        if (IsRunning)
        {
            try
            {
                _server.WriteRegister(row.SlaveId, row.Address, value);
            }
            catch (InvalidOperationException)
            {
                // 运行状态刚切换时的竞态，忽略写缓冲失败
            }
        }

        _page.RaiseProjectChanged();
    }

    private SimulatedSegmentConfig? FindSegment(byte unitId, ModbusFunctionCode area, ushort address)
        => _config.Slaves
            .FirstOrDefault(s => s.UnitId == unitId)?
            .Segments
            .FirstOrDefault(s => s.FunctionCode == area
                && address >= s.Start && address < s.Start + s.Count);

    private void OnSegmentAutoAdded(byte unitId, ModbusFunctionCode area, ushort start, ushort count)
        => Dispatcher.UIThread.Post(() => MergeAutoSegment(unitId, area, start, count));

    private void OnDataChanged(byte unitId, ModbusFunctionCode area, IReadOnlyList<int> addresses)
        => Dispatcher.UIThread.Post(() => SyncExternalValues(unitId, area, addresses));

    /// <summary>主站写入后：刷新行显示并把值持久化进区段配置</summary>
    private void SyncExternalValues(byte unitId, ModbusFunctionCode area, IReadOnlyList<int> addresses)
    {
        foreach (var address in addresses)
        {
            if (!_server.IsRunning)
            {
                continue;
            }

            var row = _rowIndex.TryGetValue((unitId, area, address), out var found) ? found : null;
            if (row is null)
            {
                continue;
            }

            var segment = FindSegment(unitId, area, (ushort)address);
            if (segment is null)
            {
                continue;
            }

            if (row.IsCoil)
            {
                var value = _server.ReadCoil(unitId, (ushort)address);
                segment.CoilValues[(ushort)address] = value;
                row.SetValues(value, 0);
            }
            else
            {
                var value = _server.ReadRegister(unitId, (ushort)address);
                segment.RegisterValues[(ushort)address] = value;
                row.SetValues(false, value);
            }
        }

        _page.RaiseProjectChanged();
    }

    /// <summary>主站访问触发：与已有区段合并（值按地址保留）并重建展示</summary>
    private void MergeAutoSegment(byte unitId, ModbusFunctionCode area, ushort start, ushort count)
    {
        var slaveConfig = _config.Slaves.FirstOrDefault(s => s.UnitId == unitId);
        if (slaveConfig is null)
        {
            return;
        }

        var existing = slaveConfig.Segments
            .Where(s => s.FunctionCode == area)
            .ToList();
        var merged = SimulatorSegments.Merge(
            existing.Select(s => SegmentRange.FromCount(s.Start, s.Count))
                .Append(SegmentRange.FromCount(start, count)));

        var rebuilt = new List<SimulatedSegmentConfig>();
        foreach (var range in merged)
        {
            var config = new SimulatedSegmentConfig
            {
                FunctionCode = area,
                Start = range.Start,
                Count = range.Count,
            };
            foreach (var old in existing)
            {
                var oldRange = SegmentRange.FromCount(old.Start, old.Count);
                if (!SimulatorSegments.Overlaps(oldRange, range))
                {
                    continue;
                }

                foreach (var kv in old.CoilValues)
                {
                    if (kv.Key >= range.Start && kv.Key <= range.End)
                    {
                        config.CoilValues[kv.Key] = kv.Value;
                    }
                }

                foreach (var kv in old.RegisterValues)
                {
                    if (kv.Key >= range.Start && kv.Key <= range.End)
                    {
                        config.RegisterValues[kv.Key] = kv.Value;
                    }
                }
            }

            rebuilt.Add(config);
        }

        foreach (var old in existing)
        {
            slaveConfig.Segments.Remove(old);
        }

        slaveConfig.Segments.AddRange(rebuilt);
        SyncMirror(unitId);
        RebuildChips();
        RebuildRows();
        _page.RaiseProjectChanged();
    }

    /// <summary>启动后把持久化值写入运行缓冲</summary>
    private void ApplyPersistedValues()
    {
        foreach (var slave in _config.Slaves)
        {
            foreach (var segment in slave.Segments)
            {
                foreach (var kv in segment.CoilValues)
                {
                    _server.WriteCoil(slave.UnitId, kv.Key, kv.Value);
                }

                foreach (var kv in segment.RegisterValues)
                {
                    _server.WriteRegister(slave.UnitId, kv.Key, kv.Value);
                }
            }
        }
    }

    #endregion

    #region 展示重建

    private void RebuildChips()
    {
        Segments.Clear();
        foreach (var slave in _config.Slaves)
        {
            foreach (var area in AreaOptions)
            {
                foreach (var segment in slave.Segments.Where(s => s.FunctionCode == area).OrderBy(s => s.Start))
                {
                    var display = Strings.Format(
                        "Sim_SegmentDisplay",
                        slave.UnitId,
                        Strings.Get("FC_" + area),
                        segment.Start,
                        segment.Start + segment.Count - 1);
                    Segments.Add(new SimulatorSegmentChip(
                        slave.UnitId, area, segment.Start, segment.Count, display,
                        () => RemoveSegment(Segments.FirstOrDefault(c =>
                            c.UnitId == slave.UnitId && c.FunctionCode == area && c.Start == segment.Start)
                            ?? throw new InvalidOperationException("区段标签片已不存在"))));
                }
            }
        }
    }

    private void RebuildRows()
    {
        Rows.Clear();
        _rowIndex.Clear();
        foreach (var slave in _config.Slaves)
        {
            foreach (var area in AreaOptions)
            {
                foreach (var segment in slave.Segments.Where(s => s.FunctionCode == area).OrderBy(s => s.Start))
                {
                    for (int address = segment.Start; address < segment.Start + segment.Count; address++)
                    {
                        var row = CreateRow(slave.UnitId, area, (ushort)address, segment);
                        Rows.Add(row);
                        _rowIndex[(slave.UnitId, area, address)] = row;
                    }
                }
            }
        }
    }

    private SimulatorRegisterRow CreateRow(byte unitId, ModbusFunctionCode area, ushort address, SimulatedSegmentConfig segment)
    {
        var isCoil = area is ModbusFunctionCode.ReadCoils or ModbusFunctionCode.ReadDiscreteInputs;
        if (isCoil)
        {
            if (!segment.CoilValues.TryGetValue(address, out var boolValue) && IsRunning)
            {
                boolValue = _server.ReadCoil(unitId, address);
            }

            return new SimulatorRegisterRow(this, unitId, area, address, boolValue, 0);
        }

        if (!segment.RegisterValues.TryGetValue(address, out var registerValue) && IsRunning)
        {
            registerValue = _server.ReadRegister(unitId, address);
        }

        return new SimulatorRegisterRow(this, unitId, area, address, false, registerValue);
    }

    #endregion

    #region 导出与生命周期

    /// <summary>导出当前卡片配置（直接返回被持续更新的配置对象）</summary>
    public SimulatedServerConfig ExportConfig() => _config;

    public void Dispose()
    {
        _server.SegmentAutoAdded -= OnSegmentAutoAdded;
        _server.DataChanged -= OnDataChanged;
        _server.Dispose();
    }

    #endregion
}

/// <summary>虚拟 PLC 运行状态（驱动状态点颜色）</summary>
public enum VirtualPlcStatus
{
    /// <summary>已停止</summary>
    Stopped,

    /// <summary>运行中</summary>
    Running,

    /// <summary>启动失败</summary>
    Failed,
}

/// <summary>PLC模拟器页：多虚拟 PLC 管理、标签筛选与寄存器表</summary>
public sealed partial class PlcSimulatorViewModel : ViewModelBase, IDisposable
{
    #region 字段与构造

    private readonly IDialogService _dialogService;

    /// <summary>模拟器配置变化（通知外壳保存工程）</summary>
    public event EventHandler? ProjectChanged;

    public PlcSimulatorViewModel(IDialogService dialogService, PollerProject project)
    {
        _dialogService = dialogService;
        foreach (var server in project.Simulator.Servers)
        {
            Plcs.Add(new VirtualPlcViewModel(this, server));
        }

        RefreshTagFilters();
        RefreshAggregates();
        ApplyFilter();
    }

    #endregion

    #region 虚拟 PLC 集合与筛选

    /// <summary>虚拟 PLC 卡片集合</summary>
    public ObservableCollection<VirtualPlcViewModel> Plcs { get; } = [];

    /// <summary>筛选后展示的虚拟 PLC 卡片</summary>
    public ObservableCollection<VirtualPlcViewModel> FilteredPlcs { get; } = [];

    /// <summary>标签筛选项（多选过滤）</summary>
    public ObservableCollection<TagFilterItem> TagFilters { get; } = [];

    /// <summary>标签筛选摘要文本</summary>
    public string TagFilterSummary
    {
        get
        {
            var selected = TagFilters.Where(t => t.IsChecked).Select(t => t.Name).ToList();
            return selected.Count == 0 ? Strings.Get("Sim_TagAll") : string.Join(',', selected);
        }
    }

    /// <summary>是否存在虚拟 PLC</summary>
    public bool HasNoPlcs => Plcs.Count == 0;

    /// <summary>是否有虚拟 PLC 但筛选结果为空</summary>
    public bool HasNoMatches => Plcs.Count > 0 && FilteredPlcs.Count == 0;

    /// <summary>是否有卡片运行中</summary>
    [ObservableProperty]
    public partial bool IsAnyRunning { get; set; }

    /// <summary>顶部总状态文本</summary>
    [ObservableProperty]
    public partial string TotalStatusText { get; set; } = Strings.Get("Sim_TotalIdle");

    /// <summary>PLC 名称/标签搜索文本</summary>
    [ObservableProperty]
    public partial string PlcSearchText { get; set; } = string.Empty;

    partial void OnPlcSearchTextChanged(string value)
    {
        ApplyFilter();
        OnPropertyChanged(nameof(HasPlcSearchText));
    }

    /// <summary>是否有搜索关键字（清空按钮显隐）</summary>
    public bool HasPlcSearchText => PlcSearchText.Length > 0;

    /// <summary>清空搜索框</summary>
    [RelayCommand]
    private void ClearSearch() => PlcSearchText = string.Empty;

    /// <summary>汇总状态刷新（卡片启停与增删后调用）</summary>
    public void RefreshAggregates()
    {
        IsAnyRunning = Plcs.Any(p => p.IsRunning);
        TotalStatusText = Strings.Format("Sim_TotalStatus", Plcs.Count(p => p.IsRunning), Plcs.Count);
        OnPropertyChanged(nameof(HasNoPlcs));
        OnPropertyChanged(nameof(HasNoMatches));
        OnPropertyChanged(nameof(TagFilterSummary));
    }

    [RelayCommand]
    private async Task StartAllAsync()
    {
        foreach (var plc in Plcs.ToList())
        {
            await plc.StartCommand.ExecuteAsync(null);
        }
    }

    [RelayCommand]
    private async Task StopAllAsync()
    {
        foreach (var plc in Plcs.ToList())
        {
            await plc.StopCommand.ExecuteAsync(null);
        }
    }

    /// <summary>删除虚拟 PLC（页面命令入口）</summary>
    [RelayCommand]
    private Task RemovePlcAsync(VirtualPlcViewModel? plc)
        => RemovePlcInternal(plc);

    /// <summary>删除虚拟 PLC（确认后级联删除从站、区段与数据；卡片命令与页面命令共用）</summary>
    internal async Task RemovePlcInternal(VirtualPlcViewModel? plc)
    {
        if (plc is null)
        {
            return;
        }

        var confirmed = await ConfirmAsync(
            Strings.Get("Sim_DeletePlcTitle"),
            Strings.Format("Sim_DeletePlcMessage", plc.Name));
        if (!confirmed)
        {
            return;
        }

        plc.Dispose();
        Plcs.Remove(plc);
        RefreshTagFilters();
        RefreshAggregates();
        ApplyFilter();
        RaiseProjectChanged();
    }

    /// <summary>供卡片调用的删除确认</summary>
    internal Task<bool> ConfirmAsync(string title, string message)
        => _dialogService.ShowConfirmAsync(title, message);

    #endregion

    #region 新建虚拟 PLC

    /// <summary>打开新建虚拟 PLC 模态对话框（协议/参数/多数据区段）</summary>
    [RelayCommand]
    private async Task ShowAddPlcDialogAsync()
    {
        var dialog = new SimulatorPlcDialogViewModel(
            Plcs.Select(p => p.Name).ToList(),
            Plcs.Where(p => p.IsTcp).Select(p => p.ExportConfig().Port).ToList(),
            EnumerateTagNames().ToList());
        var result = await _dialogService.ShowSimulatorPlcDialogAsync(dialog);
        if (result is null)
        {
            return;
        }

        Plcs.Add(new VirtualPlcViewModel(this, result));
        RefreshTagFilters();
        RefreshAggregates();
        ApplyFilter();
        RaiseProjectChanged();
    }

    private IEnumerable<string> EnumerateTagNames()
        => Plcs
            .SelectMany(p => p.Tags)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(t => t, StringComparer.Ordinal);

    #endregion

    #region 筛选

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
                    ApplyFilter();
                    OnPropertyChanged(nameof(TagFilterSummary));
                }
            };
            TagFilters.Add(item);
        }
    }

    /// <summary>按勾选标签与名称/标签关键字过滤展示的虚拟 PLC（关键字不区分大小写包含匹配）</summary>
    private void ApplyFilter()
    {
        var selectedTags = TagFilters.Where(t => t.IsChecked).Select(t => t.Name).ToHashSet(StringComparer.Ordinal);
        var keyword = PlcSearchText.Trim();

        FilteredPlcs.Clear();
        foreach (var plc in Plcs)
        {
            var matchesTag = selectedTags.Count == 0 || plc.Tags.Any(selectedTags.Contains);
            var matchesKeyword = keyword.Length == 0
                || plc.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                || plc.Tags.Any(t => t.Contains(keyword, StringComparison.OrdinalIgnoreCase));
            if (matchesTag && matchesKeyword)
            {
                FilteredPlcs.Add(plc);
            }
        }

        OnPropertyChanged(nameof(HasNoPlcs));
        OnPropertyChanged(nameof(HasNoMatches));
    }

    /// <summary>外部强制刷新过滤（搜索框 TextChanged 兜底路径）</summary>
    public void RefreshFilter() => ApplyFilter();

    #endregion

    #region 导出与生命周期

    /// <summary>导出模拟器配置（保存工程用）</summary>
    public SimulatorConfig ExportSimulatorConfig()
        => new() { Servers = Plcs.Select(p => p.ExportConfig()).ToList() };

    /// <summary>通知外壳保存工程</summary>
    public void RaiseProjectChanged()
        => ProjectChanged?.Invoke(this, EventArgs.Empty);

    public void Dispose()
    {
        foreach (var plc in Plcs)
        {
            plc.Dispose();
        }
    }

    #endregion
}
