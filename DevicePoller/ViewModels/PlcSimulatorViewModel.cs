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

/// <summary>寄存器/线圈数据行：持久化点位的类型化视图（按字序+类型解码显示、可编辑）</summary>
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

    /// <summary>点位名称（未命名为空；编辑提交后同步配置）</summary>
    [ObservableProperty]
    public partial string PointName { get; set; }

    /// <summary>是否为位区（线圈/离散输入，布尔编辑）</summary>
    public bool IsBit => FunctionCode is ModbusFunctionCode.ReadCoils or ModbusFunctionCode.ReadDiscreteInputs;

    /// <summary>布尔值（位区行使用）</summary>
    [ObservableProperty]
    public partial bool BoolValue { get; set; }

    /// <summary>解码值文本（寄存器行使用，按类型格式）</summary>
    [ObservableProperty]
    public partial string ValueText { get; set; }

    /// <summary>删除本数据点位命令（由所属虚拟 PLC 注入删除逻辑）</summary>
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
        _suppressChanged = true;
        PointName = pointName;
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

    partial void OnPointNameChanged(string value)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        if (!string.Equals(value, trimmed, StringComparison.Ordinal))
        {
            _suppressChanged = true;
            PointName = trimmed;
            _suppressChanged = false;
        }

        if (!_suppressChanged)
        {
            _owner.ApplyPointName(this, PointName);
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
}

/// <summary>一键写入点位选项：汇总页面内已配置的类型化数据行供脚本选择</summary>
public sealed class SimulatorWritePointViewModel
{
    public SimulatorWritePointViewModel(VirtualPlcViewModel plc, SimulatorRegisterRow row)
    {
        Plc = plc;
        Row = row;
    }

    /// <summary>目标虚拟 PLC</summary>
    public VirtualPlcViewModel Plc { get; }

    /// <summary>目标类型化数据行</summary>
    public SimulatorRegisterRow Row { get; }

    /// <summary>点位名称；未命名时显示“未命名”</summary>
    public string PointName => string.IsNullOrWhiteSpace(Row.PointName)
        ? Strings.Get("Sim_PointUnnamed")
        : Row.PointName;

    /// <summary>下拉显示文本；点位名称放最前，便于按名称查找</summary>
    public string Display => string.Join(" / ",
    [
        PointName,
        Plc.Name,
        Strings.Format("Sim_SlaveUnit", Row.SlaveId),
        Strings.Get("FC_" + Row.FunctionCode),
        Row.Address.ToString(),
        Row.TypeDisplay,
    ]);
}

/// <summary>一键写入脚本：可跨虚拟 PLC 按步骤顺序写入多个点位</summary>
public sealed partial class SimulatorWriteScriptViewModel : ViewModelBase
{
    #region 字段与构造

    private readonly PlcSimulatorViewModel _page;

    internal SimulatorWriteScriptViewModel(PlcSimulatorViewModel page, SimulatorWriteScriptConfig config)
    {
        _page = page;
        Config = config;
        Name = config.Name;
        ExecuteCommand = new RelayCommand(() => _page.ExecuteWriteScript(this));
        foreach (var step in config.Steps)
        {
            Steps.Add(new SimulatorWriteStepViewModel(this, step));
        }
        RefreshSteps();
    }

    #endregion

    #region 脚本属性

    internal SimulatorWriteScriptConfig Config { get; }

    /// <summary>脚本名称</summary>
    [ObservableProperty]
    public partial string Name { get; set; }

    /// <summary>写入步骤；列表顺序即执行顺序</summary>
    public ObservableCollection<SimulatorWriteStepViewModel> Steps { get; } = [];

    /// <summary>执行脚本命令</summary>
    public RelayCommand ExecuteCommand { get; }

    /// <summary>步骤数量展示</summary>
    public string StepCountDisplay => Strings.Format("Sim_ScriptStepCount", Steps.Count);

    /// <summary>是否已有写入步骤（供空状态展示）</summary>
    public bool HasSteps => Steps.Count > 0;

    partial void OnNameChanged(string value) => Config.Name = value;

    #endregion

    #region 步骤管理

    internal void AddStep(SimulatorWriteStepConfig config)
    {
        Config.Steps.Add(config);
        Steps.Add(new SimulatorWriteStepViewModel(this, config));
        RefreshSteps();
    }

    internal void MoveStep(SimulatorWriteStepViewModel step, int offset)
    {
        var index = Steps.IndexOf(step);
        var target = index + offset;
        if (index < 0 || target < 0 || target >= Steps.Count)
        {
            return;
        }

        Steps.Move(index, target);
        var configIndex = Config.Steps.IndexOf(step.Config);
        if (configIndex >= 0)
        {
            Config.Steps.RemoveAt(configIndex);
            Config.Steps.Insert(target, step.Config);
        }

        RefreshSteps();
        _page.RaiseProjectChanged();
    }

    internal void RemoveStep(SimulatorWriteStepViewModel step)
    {
        if (Steps.Remove(step))
        {
            Config.Steps.Remove(step.Config);
            RefreshSteps();
            _page.RaiseProjectChanged();
        }
    }

    internal void RefreshSteps()
    {
        for (var i = 0; i < Steps.Count; i++)
        {
            Steps[i].Refresh(i);
        }
        OnPropertyChanged(nameof(StepCountDisplay));
        OnPropertyChanged(nameof(HasSteps));
    }

    internal SimulatorWritePointViewModel? FindPoint(SimulatorWriteStepConfig config)
        => _page.FindWritePoint(config);

    #endregion
}

/// <summary>一键写入步骤：展示并编辑一个点位的写入值</summary>
public sealed partial class SimulatorWriteStepViewModel : ViewModelBase
{
    #region 字段与构造

    private readonly SimulatorWriteScriptViewModel _owner;

    internal SimulatorWriteStepViewModel(SimulatorWriteScriptViewModel owner, SimulatorWriteStepConfig config)
    {
        _owner = owner;
        Config = config;
        ValueText = config.ValueText;
        MoveUpCommand = new RelayCommand(() => _owner.MoveStep(this, -1));
        MoveDownCommand = new RelayCommand(() => _owner.MoveStep(this, 1));
        RemoveCommand = new RelayCommand(() => _owner.RemoveStep(this));
    }

    #endregion

    #region 步骤属性

    internal SimulatorWriteStepConfig Config { get; }

    /// <summary>执行顺序，从 1 开始</summary>
    public int Sequence { get; private set; }

    /// <summary>目标虚拟 PLC 名称</summary>
    public string ServerName => Config.ServerName;

    /// <summary>目标从站号</summary>
    public byte SlaveId => Config.SlaveId;

    /// <summary>目标区类型</summary>
    public ModbusFunctionCode FunctionCode => Config.FunctionCode;

    /// <summary>目标区类型显示名</summary>
    public string AreaDisplay => Strings.Get("FC_" + Config.FunctionCode);

    /// <summary>目标地址</summary>
    public ushort Address => Config.Address;

    /// <summary>目标数据类型简称</summary>
    public string TypeDisplay => RegisterDataTypeInfo.ShortName(Config.DataType);

    /// <summary>点位名称展示；引用失效时显示缺失提示</summary>
    public string PointNameDisplay { get; private set; } = string.Empty;

    /// <summary>点位是否已不存在</summary>
    public bool IsPointMissing { get; private set; } = true;

    /// <summary>是否可上移</summary>
    public bool CanMoveUp { get; private set; }

    /// <summary>是否可下移</summary>
    public bool CanMoveDown { get; private set; }

    /// <summary>写入值文本；Bool 支持 0/1/True/False</summary>
    [ObservableProperty]
    public partial string ValueText { get; set; }

    /// <summary>上移命令</summary>
    public RelayCommand MoveUpCommand { get; }

    /// <summary>下移命令</summary>
    public RelayCommand MoveDownCommand { get; }

    /// <summary>删除步骤命令</summary>
    public RelayCommand RemoveCommand { get; }

    partial void OnValueTextChanged(string value) => Config.ValueText = value;

    internal void Refresh(int index)
    {
        Sequence = index + 1;
        CanMoveUp = index > 0;
        CanMoveDown = index < _owner.Steps.Count - 1;
        var point = _owner.FindPoint(Config);
        IsPointMissing = point is null;
        PointNameDisplay = point?.PointName ?? Strings.Get("Sim_PointMissing");
        OnPropertyChanged(string.Empty);
    }

    #endregion
}/// <summary>
/// 虚拟 PLC 卡片：一个 Modbus TCP/RTU 从站服务实例（多实例并行）
/// 原始存储按“从站 × 四区”稀疏持久化；数据点位是存储之上的类型化视图；
/// 字序为 PLC 级，决定全部点位解码/编码时的字序；数据变更双向同步并触发工程保存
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

        foreach (var unitId in config.Slaves.Select(s => s.UnitId)
                     .Concat(config.Points.Select(p => p.UnitId))
                     .Distinct())
        {
            EnsureStorage(unitId);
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

    /// <summary>按输入删除从站（确认后级联删除其点位定义；原始存储随从站一并删除）</summary>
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
            return Strings.Get("Sim_PointInvalid");
        }

        var block = RegisterDataTypeInfo.RegisterCount(dataType);
        var span = (long)count * block;
        if (span - 1 > ushort.MaxValue - start)
        {
            return Strings.Get("Sim_PointInvalid");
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
            return Strings.Get("Sim_PointExists");
        }

        EnsureStorage(unitId);
        _config.Points.AddRange(points);
        RebuildRows();
        _page.RefreshWritePointOptions();
        _page.RaiseProjectChanged();
        return null;
    }

    /// <summary>删除点位定义；从站原始值保留，供后续补建同定义点位时恢复</summary>
    private void RemovePoint(SimulatedPointConfig point)
    {
        if (!_config.Points.Remove(point))
        {
            return;
        }

        RebuildRows();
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
        WriteBitValue(row, value);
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
        var words = SimulatorTypedValue.Encode(text, _config.WordOrder, row.DataType);
        if (words is null)
        {
            // 非法输入：回退为当前解码值
            row.SetValues(row.BoolValue, DecodeRowText(row));
            return;
        }

        WriteTypedValue(row, words);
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
            return new SimulatorRegisterRow(
                this,
                slave.UnitId,
                point.FunctionCode,
                RegisterDataType.Bool,
                point.Address,
                point.Name,
                boolValue,
                boolValue ? "1" : "0",
                () => RemovePoint(point));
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
        return new SimulatorRegisterRow(
            this,
            slave.UnitId,
            point.FunctionCode,
            point.DataType,
            point.Address,
            point.Name,
            false,
            text,
            () => RemovePoint(point));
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

        foreach (var script in project.Simulator.WriteScripts)
        {
            WriteScripts.Add(new SimulatorWriteScriptViewModel(this, script));
        }

        SelectedWriteScript = WriteScripts.FirstOrDefault();
        RefreshWritePointOptions();

        PointTargetPlc = Plcs.FirstOrDefault();
        RefreshTagFilters();
        RefreshWritePointOptions();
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

    /// <summary>删除虚拟 PLC（确认后级联删除从站、点位与数据；卡片命令与页面命令共用）</summary>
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
        if (PointTargetPlc == plc)
        {
            PointTargetPlc = Plcs.FirstOrDefault();
        }

        RefreshTagFilters();
        RefreshWritePointOptions();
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

    /// <summary>数据顺序（PLC 级，决定全部点位解码/编码字序）</summary>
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
        PointTargetPlc ??= plc;
        RefreshWritePointOptions();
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
    #region 添加数据点位

    /// <summary>是否存在虚拟 PLC（点位操作可用性）</summary>
    public bool HasPlcs => Plcs.Count > 0;

    /// <summary>点位目标虚拟 PLC（下拉选择）</summary>
    [ObservableProperty]
    public partial VirtualPlcViewModel? PointTargetPlc { get; set; }

    /// <summary>点位从站号文本（1-247；从站存储不存在时自动创建）</summary>
    [ObservableProperty]
    public partial string PointSlaveIdText { get; set; } = "1";

    /// <summary>区类型下拉索引</summary>
    [ObservableProperty]
    public partial int PointAreaIndex { get; set; } = 2;

    /// <summary>点位数据类型（位区固定 Bool，寄存器区默认 Int16）</summary>
    [ObservableProperty]
    public partial RegisterDataType PointDataType { get; set; } = RegisterDataType.Int16;

    /// <summary>点位名称输入（可选；批量添加按 名称-序号 展开）</summary>
    [ObservableProperty]
    public partial string PointNameText { get; set; } = string.Empty;

    /// <summary>批量添加起始地址文本</summary>
    [ObservableProperty]
    public partial string PointStartText { get; set; } = "0";

    /// <summary>批量添加数量文本（每个元素生成一个独立点位）</summary>
    [ObservableProperty]
    public partial string PointCountText { get; set; } = "10";

    /// <summary>点位操作状态提示</summary>
    [ObservableProperty]
    public partial string? PointStatusText { get; set; }

    /// <summary>数据类型可选项（与客户端读取区一致：固定全量，含 Bool）</summary>
    public static RegisterDataType[] PointDataTypeOptions { get; } =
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

    partial void OnPointAreaIndexChanged(int value)
    {
        // 位区固定 Bool；寄存器区从 Bool 切回时恢复 Int16
        if (value is 0 or 1)
        {
            PointDataType = RegisterDataType.Bool;
        }
        else if (PointDataType == RegisterDataType.Bool)
        {
            PointDataType = RegisterDataType.Int16;
        }
    }

    /// <summary>向选中的虚拟 PLC 批量添加持久化点位</summary>
    [RelayCommand]
    private void AddPointsToPlc()
    {
        PointStatusText = null;

        var target = PointTargetPlc;
        if (target is null)
        {
            PointStatusText = Strings.Get("Sim_NoTarget");
            return;
        }

        if (!byte.TryParse(PointSlaveIdText.Trim(), out var unitId)
            || unitId is < 1 or > 247
            || !ushort.TryParse(PointStartText.Trim(), out var start)
            || !ushort.TryParse(PointCountText.Trim(), out var count))
        {
            PointStatusText = Strings.Get("Sim_PointInvalid");
            return;
        }

        var area = VirtualPlcViewModel.AreaOptions[Math.Clamp(PointAreaIndex, 0, VirtualPlcViewModel.AreaOptions.Count - 1)];
        var error = target.TryAddPoints(unitId, area, PointDataType, start, count, PointNameText);
        if (error is not null)
        {
            PointStatusText = error;
        }
        else
        {
            PointNameText = string.Empty;
        }
    }

    #endregion
    #region 一键写入脚本

    /// <summary>一键写入脚本集合（可跨虚拟 PLC）</summary>
    public ObservableCollection<SimulatorWriteScriptViewModel> WriteScripts { get; } = [];

    /// <summary>可选点位集合（来自全部虚拟 PLC 的已配置数据行）</summary>
    public ObservableCollection<SimulatorWritePointViewModel> WritePointOptions { get; } = [];

    /// <summary>当前编辑的脚本</summary>
    [ObservableProperty]
    public partial SimulatorWriteScriptViewModel? SelectedWriteScript { get; set; }

    /// <summary>当前选择的点位</summary>
    [ObservableProperty]
    public partial SimulatorWritePointViewModel? SelectedWritePoint { get; set; }

    /// <summary>新建脚本名称输入</summary>
    [ObservableProperty]
    public partial string NewWriteScriptName { get; set; } = string.Empty;

    /// <summary>添加点位时同步输入的写入值；选择点位后先带出当前值</summary>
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

    /// <summary>写入值输入提示；Bool 点位提示可接受的文本</summary>
    public string NewWriteStepValuePlaceholder => SelectedWritePoint?.Row.IsBit == true
        ? Strings.Get("Sim_BoolValuePlaceholder")
        : Strings.Get("Sim_WriteValuePlaceholder");

    partial void OnSelectedWritePointChanged(SimulatorWritePointViewModel? value)
    {
        NewWriteStepValueText = value?.Row.ValueText ?? string.Empty;
        OnPropertyChanged(nameof(NewWriteStepValuePlaceholder));
    }

    partial void OnSelectedWriteScriptChanged(SimulatorWriteScriptViewModel? value)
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
            WriteScriptStatusText = Strings.Get("Sim_ScriptNameRequired");
            return;
        }

        if (WriteScripts.Any(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            WriteScriptStatusText = Strings.Get("Sim_ScriptNameExists");
            return;
        }

        var script = new SimulatorWriteScriptViewModel(this, new SimulatorWriteScriptConfig { Name = name });
        WriteScripts.Add(script);
        SelectedWriteScript = script;
        NewWriteScriptName = string.Empty;
        OnPropertyChanged(nameof(HasWriteScripts));
        WriteScriptStatusText = Strings.Get("Sim_ScriptAdded");
        RaiseProjectChanged();
    }

    /// <summary>删除脚本（确认后保留其引用的 PLC 与点位不变）</summary>
    [RelayCommand]
    private async Task RemoveWriteScriptAsync(SimulatorWriteScriptViewModel? script)
    {
        if (script is null)
        {
            return;
        }

        var confirmed = await ConfirmAsync(
            Strings.Get("Sim_DeleteScriptTitle"),
            Strings.Format("Sim_DeleteScriptMessage", script.Name));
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
        WriteScriptStatusText = Strings.Get("Sim_ScriptRemoved");
        RaiseProjectChanged();
    }

    /// <summary>向当前脚本添加选中的点位；添加前按目标 PLC 的类型与字序校验写入值</summary>
    [RelayCommand]
    private void AddWriteStep()
    {
        WriteScriptStatusText = null;
        if (SelectedWriteScript is null)
        {
            WriteScriptStatusText = Strings.Get("Sim_NoScript");
            return;
        }

        if (SelectedWritePoint is null)
        {
            WriteScriptStatusText = Strings.Get("Sim_NoWritePoint");
            return;
        }

        var point = SelectedWritePoint;
        var valueText = NewWriteStepValueText.Trim();
        var isValid = point.Row.IsBit
            ? TryParseBoolText(valueText, out _)
            : SimulatorTypedValue.Encode(valueText, point.Plc.WordOrder, point.Row.DataType) is not null;
        if (!isValid)
        {
            WriteScriptStatusText = Strings.Get("Sim_ScriptNewValueInvalid");
            return;
        }

        SelectedWriteScript.AddStep(new SimulatorWriteStepConfig
        {
            ServerName = point.Plc.Name,
            SlaveId = point.Row.SlaveId,
            FunctionCode = point.Row.FunctionCode,
            DataType = point.Row.DataType,
            Address = point.Row.Address,
            ValueText = valueText,
        });
        RaiseProjectChanged();
    }

    /// <summary>刷新可选点位并同步脚本步骤的失效状态</summary>
    public void RefreshWritePointOptions()
    {
        var selectedKey = SelectedWritePoint is null
            ? default((string, byte, ModbusFunctionCode, RegisterDataType, ushort)?)
            : GetPointKey(SelectedWritePoint);
        WritePointOptions.Clear();
        foreach (var plc in Plcs)
        {
            foreach (var row in plc.Rows)
            {
                WritePointOptions.Add(new SimulatorWritePointViewModel(plc, row));
            }
        }

        SelectedWritePoint = WritePointOptions.FirstOrDefault(p => GetPointKey(p) == selectedKey)
            ?? WritePointOptions.FirstOrDefault();
        OnPropertyChanged(nameof(HasWritePoints));
        foreach (var script in WriteScripts)
        {
            script.RefreshSteps();
        }
    }

    internal SimulatorWritePointViewModel? FindWritePoint(SimulatorWriteStepConfig config)
        => WritePointOptions.FirstOrDefault(p =>
            string.Equals(p.Plc.Name, config.ServerName, StringComparison.OrdinalIgnoreCase)
            && p.Row.SlaveId == config.SlaveId
            && p.Row.FunctionCode == config.FunctionCode
            && p.Row.DataType == config.DataType
            && p.Row.Address == config.Address);

    /// <summary>执行脚本：先整体校验全部步骤，通过后按列表顺序写入</summary>
    internal void ExecuteWriteScript(SimulatorWriteScriptViewModel? script)
    {
        WriteScriptStatusText = null;
        if (script is null)
        {
            WriteScriptStatusText = Strings.Get("Sim_NoScript");
            return;
        }

        if (script.Steps.Count == 0)
        {
            WriteScriptStatusText = Strings.Get("Sim_ScriptNoSteps");
            return;
        }

        var prepared = new List<PreparedWriteStep>();
        foreach (var step in script.Steps)
        {
            var point = FindWritePoint(step.Config);
            if (point is null)
            {
                WriteScriptStatusText = Strings.Format("Sim_ScriptPointMissing", step.Sequence);
                return;
            }

            if (point.Row.IsBit)
            {
                if (!TryParseBoolText(step.ValueText, out var boolValue))
                {
                    WriteScriptStatusText = Strings.Format("Sim_ScriptStepValueInvalid", step.Sequence);
                    return;
                }

                prepared.Add(new PreparedWriteStep(point, boolValue, []));
            }
            else
            {
                var words = SimulatorTypedValue.Encode(step.ValueText, point.Plc.WordOrder, step.Config.DataType);
                if (words is null)
                {
                    WriteScriptStatusText = Strings.Format("Sim_ScriptStepValueInvalid", step.Sequence);
                    return;
                }

                prepared.Add(new PreparedWriteStep(point, false, words));
            }
        }

        try
        {
            foreach (var item in prepared)
            {
                if (item.Point.Row.IsBit)
                {
                    item.Point.Plc.WriteBitValue(item.Point.Row, item.BoolValue);
                }
                else
                {
                    item.Point.Plc.WriteTypedValue(item.Point.Row, item.Words);
                }
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException)
        {
            WriteScriptStatusText = Strings.Format("Sim_ScriptPartialFailed", script.Name, ex.Message);
            RaiseProjectChanged();
            return;
        }

        WriteScriptStatusText = null;
        RaiseProjectChanged();
    }

    private static (string ServerName, byte Unit, ModbusFunctionCode Area, RegisterDataType Type, ushort Address) GetPointKey(
        SimulatorWritePointViewModel point)
        => (point.Plc.Name, point.Row.SlaveId, point.Row.FunctionCode, point.Row.DataType, point.Row.Address);

    private static bool TryParseBoolText(string text, out bool value)
    {
        switch (text.Trim().ToLowerInvariant())
        {
            case "0":
            case "false":
                value = false;
                return true;
            case "1":
            case "true":
                value = true;
                return true;
            default:
                value = false;
                return false;
        }
    }

    private sealed record PreparedWriteStep(
        SimulatorWritePointViewModel Point,
        bool BoolValue,
        ushort[] Words);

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
        => new()
        {
            Servers = Plcs.Select(p => p.ExportConfig()).ToList(),
            WriteScripts = WriteScripts.Select(s => s.Config).ToList(),
        };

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
