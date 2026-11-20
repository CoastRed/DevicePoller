using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using DevicePoller.Localization;
using DevicePoller.Services;
using System.Collections.ObjectModel;
using System.IO.Ports;

namespace DevicePoller.ViewModels;

/// <summary>寄存器/线圈数据行：区段的类型化元素（每元素一行，按字序+类型解码显示、可编辑）</summary>
public sealed partial class SimulatorRegisterRow : ViewModelBase
{
    private readonly VirtualPlcViewModel _owner;
    private bool _suppressChanged;

    /// <summary>从站号</summary>
    public byte SlaveId { get; }

    /// <summary>区类型（四个读功能码之一）</summary>
    public ModbusFunctionCode FunctionCode { get; }

    /// <summary>数据类型（决定解码方式与占用寄存器数）</summary>
    public RegisterDataType DataType { get; }

    /// <summary>类型简称（bool/short/ushort/int/uint/long/ulong/float/double）</summary>
    public string TypeDisplay => RegisterDataTypeInfo.ShortName(DataType);

    /// <summary>元素首地址（0 基）</summary>
    public ushort Address { get; }

    /// <summary>点位名称（单元素区段为名称本身，多元素为 名称-序号；未命名为空）</summary>
    public string PointName { get; }

    /// <summary>是否为位区（线圈/离散输入，布尔编辑）</summary>
    public bool IsBit => FunctionCode is ModbusFunctionCode.ReadCoils or ModbusFunctionCode.ReadDiscreteInputs;

    /// <summary>布尔值（位区行使用）</summary>
    [ObservableProperty]
    public partial bool BoolValue { get; set; }

    /// <summary>解码值文本（寄存器行使用，按类型格式）</summary>
    [ObservableProperty]
    public partial string ValueText { get; set; }

    /// <summary>删除本行所属区段命令（由所属虚拟 PLC 注入删除逻辑）</summary>
    public RelayCommand RemoveCommand { get; }

    public SimulatorRegisterRow(
        VirtualPlcViewModel owner,
        byte slaveId,
        ModbusFunctionCode functionCode,
        RegisterDataType dataType,
        ushort address,
        string pointName,
        bool boolValue,
        string valueText,
        Action remove)
    {
        _owner = owner;
        RemoveCommand = new RelayCommand(remove);
        SlaveId = slaveId;
        FunctionCode = functionCode;
        DataType = dataType;
        Address = address;
        PointName = pointName;
        _suppressChanged = true;
        BoolValue = boolValue;
        ValueText = valueText;
        _suppressChanged = false;
    }

    partial void OnBoolValueChanged(bool value)
    {
        if (!_suppressChanged)
        {
            _owner.ApplyBitValue(this, value);
        }
    }

    partial void OnValueTextChanged(string value)
    {
        if (!_suppressChanged)
        {
            _owner.ApplyTypedValue(this, value);
        }
    }

    /// <summary>外部（主站写入/重建）更新显示，不触发写回</summary>
    public void SetValues(bool boolValue, string valueText)
    {
        _suppressChanged = true;
        BoolValue = boolValue;
        ValueText = valueText;
        _suppressChanged = false;
    }
}/// <summary>
/// 虚拟 PLC 卡片：一个 Modbus TCP/RTU 从站服务实例（多实例并行）
/// 原始存储按“从站 × 四区”稀疏持久化；数据区段是存储之上的类型化视图；
/// 字序为 PLC 级，决定全部区段解码/编码时的字序；数据变更双向同步并触发工程保存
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
    private readonly Dictionary<(byte Unit, ModbusFunctionCode Area, RegisterDataType Type, int Address), SimulatorRegisterRow> _rowIndex = [];

    public VirtualPlcViewModel(PlcSimulatorViewModel page, SimulatedServerConfig config)
    {
        _page = page;
        _config = config;
        _server = new SimulatedPlcServer();
        _server.DataChanged += OnDataChanged;

        foreach (var slave in config.Slaves)
        {
            _server.EnsureUnit(slave.UnitId);
        }

        RebuildRows();
        StatusText = Strings.Get("Sim_Stopped");
    }

    #endregion

    #region 卡片头状态与启停

    /// <summary>虚拟 PLC 名称（创建后不可改）</summary>
    public string Name => _config.Name;

    /// <summary>标签列表</summary>
    public IReadOnlyList<string> Tags => _config.Tags;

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

    /// <summary>状态文本</summary>
    [ObservableProperty]
    public partial string StatusText { get; set; }

    /// <summary>是否展开数据表格（收起后仅显示分组头）</summary>
    [ObservableProperty]
    public partial bool IsExpanded { get; set; } = true;

    /// <summary>切换展开/收起</summary>
    [RelayCommand]
    private void ToggleExpanded()
        => IsExpanded = !IsExpanded;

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
                StatusText = Strings.Get("Sim_MaxUnitInvalid");
                return Task.CompletedTask;
            }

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

    /// <summary>从站号输入（按编号删除从站）</summary>
    [ObservableProperty]
    public partial string NewSlaveIdText { get; set; } = "1";

    /// <summary>从站操作状态提示</summary>
    [ObservableProperty]
    public partial string? SlaveStatusText { get; set; }

    /// <summary>按输入删除从站（确认后级联删除其区段；原始存储随从站一并删除）</summary>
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

    /// <summary>寄存器/线圈数据行（全部从站汇总展示，每元素一行）</summary>
    public ObservableCollection<SimulatorRegisterRow> Rows { get; } = [];

    /// <summary>
    /// 向指定从站添加数据区段（类型化视图；从站不存在时自动创建；
    /// 完全相同的区段重复添加将被拒绝；允许同地址不同类型并存）
    /// </summary>
    public string? TryAddSegment(byte unitId, ModbusFunctionCode area, RegisterDataType dataType, ushort start, ushort count, string name)
    {
        var isBitArea = area is ModbusFunctionCode.ReadCoils or ModbusFunctionCode.ReadDiscreteInputs;
        if (count < 1
            || (isBitArea && dataType != RegisterDataType.Bool)
            || (!isBitArea && dataType == RegisterDataType.Bool))
        {
            return Strings.Get("Sim_SegmentInvalid");
        }

        var block = RegisterDataTypeInfo.RegisterCount(dataType);
        long span = (long)count * block;
        if (start > ushort.MaxValue || span - 1 > ushort.MaxValue - start)
        {
            return Strings.Get("Sim_SegmentInvalid");
        }

        var slaveConfig = _config.Slaves.FirstOrDefault(s => s.UnitId == unitId);
        if (slaveConfig is null)
        {
            slaveConfig = new SimulatedSlaveConfig { UnitId = unitId };
            _config.Slaves.Add(slaveConfig);
            _server.EnsureUnit(unitId);
            OnPropertyChanged(nameof(HasSlaves));
        }

        if (slaveConfig.Segments.Any(s =>
                s.FunctionCode == area && s.DataType == dataType && s.Start == start && s.Count == count))
        {
            return Strings.Get("Sim_SegmentExists");
        }

        slaveConfig.Segments.Add(new SimulatedSegmentConfig
        {
            Name = name.Trim(),
            FunctionCode = area,
            Start = start,
            Count = count,
            DataType = dataType,
        });
        RebuildRows();
        _page.RaiseProjectChanged();
        return null;
    }

    /// <summary>
    /// 删除行对应元素：单元素段整段删除；首/尾元素收缩段边界；中间元素拆分为两段（原始存储保留）
    /// </summary>
    private void DeleteRowFor(byte unitId, ModbusFunctionCode area, RegisterDataType dataType, ushort address)
    {
        var slaveConfig = FindSlave(unitId);
        if (slaveConfig is null)
        {
            return;
        }

        var block = RegisterDataTypeInfo.RegisterCount(dataType);
        var segment = slaveConfig.Segments.FirstOrDefault(s =>
            s.FunctionCode == area
            && s.DataType == dataType
            && address >= s.Start
            && address < s.Start + (long)s.Count * block);
        if (segment is null)
        {
            return;
        }

        var index = (int)((address - segment.Start) / block);
        slaveConfig.Segments.Remove(segment);

        if (segment.Count == 1)
        {
            // 单元素段：整段删除
        }
        else if (index == 0)
        {
            slaveConfig.Segments.Add(new SimulatedSegmentConfig
            {
                FunctionCode = area,
                DataType = dataType,
                Start = (ushort)(segment.Start + block),
                Count = (ushort)(segment.Count - 1),
            });
        }
        else if (index == segment.Count - 1)
        {
            slaveConfig.Segments.Add(new SimulatedSegmentConfig
            {
                FunctionCode = area,
                DataType = dataType,
                Start = segment.Start,
                Count = (ushort)(segment.Count - 1),
            });
        }
        else
        {
            // 中间元素：拆分为前后两段
            slaveConfig.Segments.Add(new SimulatedSegmentConfig
            {
                FunctionCode = area,
                DataType = dataType,
                Start = segment.Start,
                Count = (ushort)index,
            });
            slaveConfig.Segments.Add(new SimulatedSegmentConfig
            {
                FunctionCode = area,
                DataType = dataType,
                Start = (ushort)(address + block),
                Count = (ushort)(segment.Count - index - 1),
            });
        }

        RebuildRows();
        _page.RaiseProjectChanged();
    }

    #endregion

    #region 数据行写回与外部同步

    private SimulatedSlaveConfig? FindSlave(byte unitId)
        => _config.Slaves.FirstOrDefault(s => s.UnitId == unitId);

    /// <summary>位区行编辑写回（从站级稀疏存储 + 运行缓冲）</summary>
    internal void ApplyBitValue(SimulatorRegisterRow row, bool value)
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

        _page.RaiseProjectChanged();
    }

    /// <summary>
    /// 寄存器行编辑写回：按“字序 + 类型”解析文本并拆成原始字，
    /// 写入从站级稀疏存储与运行缓冲；非法或溢出时行内回退
    /// </summary>
    internal void ApplyTypedValue(SimulatorRegisterRow row, string text)
    {
        var words = SimulatorTypedValue.Encode(text, _config.WordOrder, row.DataType);
        if (words is null)
        {
            // 非法输入：回退为当前解码值
            row.SetValues(row.BoolValue, DecodeRowText(row));
            return;
        }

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
        _page.RaiseProjectChanged();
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

    #region 展示重建

    private void RebuildRows()
    {
        Rows.Clear();
        _rowIndex.Clear();
        var entries = new List<(SimulatedSlaveConfig Slave, ModbusFunctionCode Area, SimulatedSegmentConfig Segment, ushort Address, int Index)>();
        foreach (var slave in _config.Slaves)
        {
            foreach (var segment in slave.Segments)
            {
                var block = RegisterDataTypeInfo.RegisterCount(segment.DataType);
                for (var i = 0; i < segment.Count; i++)
                {
                    entries.Add((slave, segment.FunctionCode, segment, (ushort)(segment.Start + i * block), i));
                }
            }
        }

        // 排序规则：从站号 → 区类型 → 地址 → 数据类型
        var areaOrder = AreaOptions.Select((area, index) => (area, index)).ToDictionary(x => x.area, x => x.index);
        foreach (var entry in entries
                     .OrderBy(e => e.Slave.UnitId)
                     .ThenBy(e => areaOrder[e.Area])
                     .ThenBy(e => e.Address)
                     .ThenBy(e => e.Segment.DataType))
        {
            var row = CreateRow(entry.Slave, entry.Area, entry.Segment, entry.Address, entry.Index);
            Rows.Add(row);
            _rowIndex[(entry.Slave.UnitId, entry.Area, entry.Segment.DataType, entry.Address)] = row;
        }
    }

    private SimulatorRegisterRow CreateRow(
        SimulatedSlaveConfig slave,
        ModbusFunctionCode area,
        SimulatedSegmentConfig segment,
        ushort address,
        int index)
    {
        var pointName = string.IsNullOrEmpty(segment.Name)
            ? string.Empty
            : segment.Count == 1 ? segment.Name : $"{segment.Name}-{index + 1}";
        var isBit = area is ModbusFunctionCode.ReadCoils or ModbusFunctionCode.ReadDiscreteInputs;
        if (isBit)
        {
            var boolValue = IsRunning
                ? area == ModbusFunctionCode.ReadCoils
                    ? _server.ReadCoil(slave.UnitId, address)
                    : _server.ReadDiscreteInput(slave.UnitId, address)
                : area == ModbusFunctionCode.ReadCoils
                    ? slave.CoilValues.TryGetValue(address, out var v) && v
                    : slave.DiscreteInputValues.TryGetValue(address, out var v2) && v2;
            return new SimulatorRegisterRow(this, slave.UnitId, area, RegisterDataType.Bool, address, pointName, boolValue, boolValue ? "1" : "0",
                () => DeleteRowFor(slave.UnitId, area, RegisterDataType.Bool, address));
        }

        var words = new ushort[RegisterDataTypeInfo.RegisterCount(segment.DataType)];
        for (var i = 0; i < words.Length; i++)
        {
            var addr = (ushort)(address + i);
            words[i] = IsRunning
                ? area == ModbusFunctionCode.ReadInputRegisters
                    ? _server.ReadInputRegister(slave.UnitId, addr)
                    : _server.ReadRegister(slave.UnitId, addr)
                : area == ModbusFunctionCode.ReadInputRegisters
                    ? slave.InputRegisterValues.TryGetValue(addr, out var v) ? v : (ushort)0
                    : slave.HoldingRegisterValues.TryGetValue(addr, out var v2) ? v2 : (ushort)0;
        }

        var text = SimulatorTypedValue.Decode(words, _config.WordOrder, segment.DataType);
        return new SimulatorRegisterRow(this, slave.UnitId, area, segment.DataType, address, pointName, false, text,
            () => DeleteRowFor(slave.UnitId, area, segment.DataType, address));
    }

    #endregion

    #region 导出与生命周期

    /// <summary>导出当前卡片配置（直接返回被持续更新的配置对象）</summary>
    public SimulatedServerConfig ExportConfig() => _config;

    public void Dispose()
    {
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

/// <summary>PLC模拟器页：多虚拟 PLC 管理、标签筛选与类型化寄存器表</summary>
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

        SegmentTargetPlc = Plcs.FirstOrDefault();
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
        OnPropertyChanged(nameof(HasPlcs));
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
        if (SegmentTargetPlc == plc)
        {
            SegmentTargetPlc = Plcs.FirstOrDefault();
        }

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

    /// <summary>新建 PLC 名称输入</summary>
    [ObservableProperty]
    public partial string NewPlcName { get; set; } = string.Empty;

    /// <summary>新建 PLC 标签输入（逗号分隔）</summary>
    [ObservableProperty]
    public partial string NewPlcTags { get; set; } = string.Empty;

    /// <summary>已有标签建议选中项（追加到输入框）</summary>
    [ObservableProperty]
    public partial string? SelectedTagSuggestion { get; set; }

    /// <summary>已有标签候选</summary>
    public ObservableCollection<string> TagSuggestions { get; } = [];

    /// <summary>协议显示名（下拉，默认 Modbus Tcp，驱动参数区动态显隐）</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewPlcProtocol))]
    [NotifyPropertyChangedFor(nameof(NewPlcIsTcp))]
    [NotifyPropertyChangedFor(nameof(NewPlcIsRtu))]
    public partial string NewPlcProtocolDisplay { get; set; } = ModbusTransportDisplay.Tcp;

    /// <summary>TCP 绑定地址（留空提交时默认 127.0.0.1）</summary>
    [ObservableProperty]
    public partial string NewPlcHost { get; set; } = "127.0.0.1";

    /// <summary>TCP 端口（默认 502）</summary>
    [ObservableProperty]
    public partial string NewPlcPort { get; set; } = "502";

    /// <summary>RTU 串口名</summary>
    [ObservableProperty]
    public partial string NewPlcPortName { get; set; } = "COM1";

    /// <summary>RTU 波特率（默认 9600）</summary>
    [ObservableProperty]
    public partial string NewPlcBaudRate { get; set; } = "9600";

    /// <summary>RTU 校验位</summary>
    [ObservableProperty]
    public partial SerialParity NewPlcParity { get; set; } = SerialParity.None;

    /// <summary>RTU 停止位</summary>
    [ObservableProperty]
    public partial SerialStopBits NewPlcStopBits { get; set; } = SerialStopBits.One;

    /// <summary>数据顺序（PLC 级，决定全部区段解码/编码字序）</summary>
    [ObservableProperty]
    public partial RegisterWordOrder NewPlcWordOrder { get; set; } = RegisterWordOrder.ABCD;

    /// <summary>响应从站上限输入（1-247，默认 32）</summary>
    [ObservableProperty]
    public partial string NewPlcMaxUnitText { get; set; } = SimulatedPlcServer.DefaultMaxResponsiveUnitId.ToString();

    /// <summary>新建状态提示</summary>
    [ObservableProperty]
    public partial string? AddPlcStatusText { get; set; }

    /// <summary>新建协议枚举（由显示名映射）</summary>
    public ModbusTransport NewPlcProtocol => ModbusTransportDisplay.ToTransport(NewPlcProtocolDisplay);

    /// <summary>TCP 参数区显隐</summary>
    public bool NewPlcIsTcp => NewPlcProtocol == ModbusTransport.Tcp;

    /// <summary>RTU 参数区显隐</summary>
    public bool NewPlcIsRtu => NewPlcProtocol == ModbusTransport.Rtu;

    /// <summary>系统可用串口（RTU 串口名下拉候选，支持手动输入兜底）</summary>
    public IReadOnlyList<string> SerialPortNames { get; } =
        [.. SerialPort.GetPortNames().OrderBy(p => p, StringComparer.OrdinalIgnoreCase)];

    /// <summary>ComboBox 选项：协议显示名</summary>
    public static string[] ProtocolDisplayOptions { get; } = ModbusTransportDisplay.All;

    /// <summary>ComboBox 选项：校验位</summary>
    public static SerialParity[] ParityOptions { get; } = [SerialParity.None, SerialParity.Even, SerialParity.Odd];

    /// <summary>ComboBox 选项：停止位</summary>
    public static SerialStopBits[] StopBitsOptions { get; } = [SerialStopBits.One, SerialStopBits.Two];

    /// <summary>ComboBox 选项：寄存器排列方式</summary>
    public static RegisterWordOrder[] WordOrderOptions { get; } =
    [
        RegisterWordOrder.ABCD,
        RegisterWordOrder.BADC,
        RegisterWordOrder.CDAB,
        RegisterWordOrder.DCBA,
    ];

    partial void OnSelectedTagSuggestionChanged(string? value)
    {
        // 选中已有标签后追加到输入框，避免覆盖已输入内容
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        var tags = ParseTags(NewPlcTags);
        if (!tags.Contains(value, StringComparer.Ordinal))
        {
            tags.Add(value);
        }

        NewPlcTags = string.Join(',', tags);
        SelectedTagSuggestion = null;
    }

    /// <summary>新建虚拟 PLC（名称/端口唯一、RTU 参数校验通过后创建卡片）</summary>
    [RelayCommand]
    private void AddPlc()
    {
        AddPlcStatusText = null;

        var name = NewPlcName.Trim();
        if (name.Length == 0)
        {
            AddPlcStatusText = Strings.Get("Sim_PlcNameRequired");
            return;
        }

        if (Plcs.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            AddPlcStatusText = Strings.Get("Sim_PlcNameExists");
            return;
        }

        if (!int.TryParse(NewPlcMaxUnitText.Trim(), out var maxUnit) || maxUnit is < 1 or > 247)
        {
            AddPlcStatusText = Strings.Get("Sim_MaxUnitInvalid");
            return;
        }

        var host = string.IsNullOrWhiteSpace(NewPlcHost) ? "127.0.0.1" : NewPlcHost.Trim();
        var port = 0;
        var portName = string.Empty;
        var baudRate = 0;
        if (NewPlcIsTcp)
        {
            if (!int.TryParse(NewPlcPort.Trim(), out port) || port is < 1 or > 65535)
            {
                AddPlcStatusText = Strings.Get("Sim_PortInvalid");
                return;
            }

            if (Plcs.Where(p => p.IsTcp).Any(p => p.ExportConfig().Port == port))
            {
                AddPlcStatusText = Strings.Get("Sim_PortExists");
                return;
            }
        }
        else
        {
            portName = NewPlcPortName.Trim();
            if (portName.Length == 0)
            {
                AddPlcStatusText = Strings.Get("Sim_InvalidPortName");
                return;
            }

            if (!int.TryParse(NewPlcBaudRate.Trim(), out baudRate) || baudRate < 1)
            {
                AddPlcStatusText = Strings.Get("Sim_InvalidBaud");
                return;
            }
        }

        var config = new SimulatedServerConfig
        {
            Name = name,
            Tags = ParseTags(NewPlcTags),
            Protocol = NewPlcProtocol,
            Host = host,
            Port = port,
            PortName = portName,
            BaudRate = baudRate,
            Parity = NewPlcParity,
            StopBits = NewPlcStopBits,
            WordOrder = NewPlcWordOrder,
            MaxResponsiveUnitId = maxUnit,
        };
        var plc = new VirtualPlcViewModel(this, config);
        Plcs.Add(plc);
        SegmentTargetPlc ??= plc;
        NewPlcName = string.Empty;
        NewPlcTags = string.Empty;
        RefreshTagFilters();
        RefreshTagSuggestions();
        RefreshAggregates();
        ApplyFilter();
        AddPlcStatusText = Strings.Get("Sim_PlcAdded");
        RaiseProjectChanged();
    }

    private static List<string> ParseTags(string text)
        => text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal)
            .ToList();

    private IEnumerable<string> EnumerateTagNames()
        => Plcs
            .SelectMany(p => p.Tags)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(t => t, StringComparer.Ordinal);

    #endregion
    #region 添加数据区段

    /// <summary>是否存在虚拟 PLC（区段操作可用性）</summary>
    public bool HasPlcs => Plcs.Count > 0;

    /// <summary>区段目标虚拟 PLC（下拉选择）</summary>
    [ObservableProperty]
    public partial VirtualPlcViewModel? SegmentTargetPlc { get; set; }

    /// <summary>区段从站号文本（1-247；从站不存在时自动创建）</summary>
    [ObservableProperty]
    public partial string SegmentSlaveIdText { get; set; } = "1";

    /// <summary>区类型下拉索引</summary>
    [ObservableProperty]
    public partial int SegmentAreaIndex { get; set; } = 2;

    /// <summary>区段数据类型（与客户端读取区一致：位区固定 Bool，寄存器区默认 Int16）</summary>
    [ObservableProperty]
    public partial RegisterDataType SegmentDataType { get; set; } = RegisterDataType.Int16;

    /// <summary>点位名称输入（可选；多元素区段按 名称-序号 展开）</summary>
    [ObservableProperty]
    public partial string SegmentNameText { get; set; } = string.Empty;

    /// <summary>区段起始地址文本</summary>
    [ObservableProperty]
    public partial string SegmentStartText { get; set; } = "0";

    /// <summary>区段数量文本（元素个数）</summary>
    [ObservableProperty]
    public partial string SegmentCountText { get; set; } = "10";

    /// <summary>区段操作状态提示</summary>
    [ObservableProperty]
    public partial string? SegmentStatusText { get; set; }

    /// <summary>数据类型可选项（与客户端读取区一致：固定全量，含 Bool）</summary>
    public static RegisterDataType[] SegmentDataTypeOptions { get; } =
    [
        RegisterDataType.Bool,
        RegisterDataType.Int16,
        RegisterDataType.UInt16,
        RegisterDataType.Int32,
        RegisterDataType.UInt32,
        RegisterDataType.Float32,
        RegisterDataType.Int64,
        RegisterDataType.UInt64,
        RegisterDataType.Float64,
    ];

    partial void OnSegmentAreaIndexChanged(int value)
    {
        // 位区固定 Bool；寄存器区从 Bool 切回时恢复 Int16（与客户端读取区一致）
        if (value is 0 or 1)
        {
            SegmentDataType = RegisterDataType.Bool;
        }
        else if (SegmentDataType == RegisterDataType.Bool)
        {
            SegmentDataType = RegisterDataType.Int16;
        }
    }

    /// <summary>向选中的虚拟 PLC 添加数据区段（从站不存在时自动创建）</summary>
    [RelayCommand]
    private void AddSegmentToPlc()
    {
        SegmentStatusText = null;

        var target = SegmentTargetPlc;
        if (target is null)
        {
            SegmentStatusText = Strings.Get("Sim_NoTarget");
            return;
        }

        if (!byte.TryParse(SegmentSlaveIdText.Trim(), out var unitId)
            || unitId is < 1 or > 247
            || !ushort.TryParse(SegmentStartText.Trim(), out var start)
            || !ushort.TryParse(SegmentCountText.Trim(), out var count))
        {
            SegmentStatusText = Strings.Get("Sim_SegmentInvalid");
            return;
        }

        var area = VirtualPlcViewModel.AreaOptions[Math.Clamp(SegmentAreaIndex, 0, VirtualPlcViewModel.AreaOptions.Count - 1)];
        var error = target.TryAddSegment(unitId, area, SegmentDataType, start, count, SegmentNameText);
        if (error is not null)
        {
            SegmentStatusText = error;
        }
        else
        {
            SegmentNameText = string.Empty;
        }
    }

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

    private void RefreshTagSuggestions()
    {
        TagSuggestions.Clear();
        foreach (var tag in EnumerateTagNames())
        {
            TagSuggestions.Add(tag);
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
