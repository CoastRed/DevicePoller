using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using DevicePoller.Core.Serial;
using DevicePoller.Localization;
using DevicePoller.Services;
using System.Collections.ObjectModel;
using DevicePoller.Core.Modbus.Simulator;
using DevicePoller.Models;
using DevicePoller.ViewModels.Base;

namespace DevicePoller.ViewModels.Plc;

/// <summary>PLC模拟器页：多虚拟 PLC 管理、标签筛选与类型化寄存器表</summary>
public sealed partial class PlcSimulatorViewModel : LocalizationAwareViewModelBase, IDisposable
{
    #region 字段与构造

    private readonly IDialogService _dialogService;
    private readonly ISerialPortEnumerator _portEnumerator;

    /// <summary>模拟器配置变化（通知外壳保存工程）</summary>
    public event EventHandler? ProjectChanged;

    /// <summary>串口枚举器由 DI 注入（桌面端为带友好名的实现）；未提供时回退系统实现，移动端由枚举器按能力返回空列表</summary>
    public PlcSimulatorViewModel(IDialogService dialogService, PollerProject project, ISerialPortEnumerator? portEnumerator = null)
    {
        _dialogService = dialogService;
        _portEnumerator = portEnumerator ?? new SystemSerialPortEnumerator();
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
            return selected.Count == 0 ? LangStrings.Get("Sim_TagAll") : string.Join(',', selected);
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
    public partial string TotalStatusText { get; set; } = LangStrings.Get("Sim_TotalIdle");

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
        TotalStatusText = LangStrings.Format("Sim_TotalStatus", Plcs.Count(p => p.IsRunning), Plcs.Count);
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
            LangStrings.Get("Sim_DeletePlcTitle"),
            LangStrings.Format("Sim_DeletePlcMessage", plc.Name));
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
        RefreshNewPlcValidation();
        RaiseProjectChanged();
    }

    /// <summary>供卡片调用的删除确认</summary>
    internal Task<bool> ConfirmAsync(string title, string message)
        => _dialogService.ShowConfirmAsync(title, message);

    #endregion

    #region 新建虚拟 PLC

    /// <summary>新建 PLC 名称输入</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewPlcNameError))]
    [NotifyPropertyChangedFor(nameof(CanAddPlc))]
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
    [NotifyPropertyChangedFor(nameof(NewPlcPortError))]
    [NotifyPropertyChangedFor(nameof(CanAddPlc))]
    public partial string NewPlcProtocolDisplay { get; set; } = ModbusTransportDisplay.Tcp;

    /// <summary>TCP 绑定地址（留空提交时默认 127.0.0.1）</summary>
    [ObservableProperty]
    public partial string NewPlcHost { get; set; } = "127.0.0.1";

    /// <summary>TCP 端口（桌面默认 Modbus 标准 502；移动系统不允许普通应用绑定 1024 以下端口，默认 1502）</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewPlcPortError))]
    [NotifyPropertyChangedFor(nameof(CanAddPlc))]
    public partial string NewPlcPort { get; set; } = FormFactor.IsMobileOS ? "1502" : "502";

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
    [NotifyPropertyChangedFor(nameof(NewPlcMaxUnitError))]
    [NotifyPropertyChangedFor(nameof(CanAddPlc))]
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

    /// <summary>系统可用串口（RTU 串口名下拉候选，支持手动输入兜底）；切到 RTU 时才枚举，避免构造期触发串口扫描</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> SerialPortNames { get; set; } = [];

    partial void OnNewPlcProtocolDisplayChanged(string value)
    {
        if (NewPlcIsRtu)
        {
            SerialPortNames = [.. _portEnumerator.GetPorts().Select(static port => port.PortName)];
        }
    }

    /// <summary>ComboBox 选项：协议显示名</summary>
    public static string[] ProtocolDisplayOptions { get; } = [ModbusTransportDisplay.Tcp, ModbusTransportDisplay.Rtu];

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

    /// <summary>新建 PLC：名称行内错误（空 / 重名；通过为 null）</summary>
    public string? NewPlcNameError
    {
        get
        {
            var name = NewPlcName.Trim();
            return name.Length == 0
                ? LangStrings.Get("Sim_PlcNameRequired")
                : Plcs.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                    ? LangStrings.Get("Sim_PlcNameExists")
                    : null;
        }
    }

    /// <summary>新建 PLC：TCP 端口行内错误（范围 / 已被占用；RTU 或通过为 null）</summary>
    public string? NewPlcPortError
    {
        get
        {
            if (!NewPlcIsTcp)
            {
                return null;
            }

            if (!int.TryParse(NewPlcPort.Trim(), out var port) || port is < 1 or > 65535)
            {
                return LangStrings.Get("Sim_PortInvalid");
            }

            // 移动系统（Android / iOS）上普通应用绑定 1024 以下的特权端口会被内核拒绝，提交前就拦住
            if (FormFactor.IsMobileOS && port < 1024)
            {
                return LangStrings.Get("Sim_PortPrivilegedMobile");
            }

            return Plcs.Where(p => p.IsTcp).Any(p => p.ExportConfig().Port == port)
                ? LangStrings.Get("Sim_PortExists")
                : null;
        }
    }

    /// <summary>新建 PLC：响应从站上限行内错误（通过为 null）</summary>
    public string? NewPlcMaxUnitError
        => int.TryParse(NewPlcMaxUnitText.Trim(), out var maxUnit) && maxUnit is >= 1 and <= 247
            ? null
            : LangStrings.Get("Sim_MaxUnitInvalid");

    /// <summary>新建 PLC 表单是否可提交（名称 / 上限 / TCP 端口行内校验全部通过）</summary>
    public bool CanAddPlc => NewPlcNameError is null && NewPlcMaxUnitError is null && NewPlcPortError is null;

    // PLC 增删后重名 / 端口占用的行内错误需要重新计算
    private void RefreshNewPlcValidation()
    {
        OnPropertyChanged(nameof(NewPlcNameError));
        OnPropertyChanged(nameof(NewPlcPortError));
        OnPropertyChanged(nameof(CanAddPlc));
    }

    /// <summary>新建虚拟 PLC（名称/端口唯一、RTU 参数校验通过后创建卡片）</summary>
    [RelayCommand]
    private void AddPlc()
    {
        AddPlcStatusText = null;

        // 行内校验与提交同源：名称 / 从站上限 / TCP 端口任一未通过即拒绝，文案与行内提示一致
        if (NewPlcNameError is not null || NewPlcMaxUnitError is not null || (NewPlcIsTcp && NewPlcPortError is not null))
        {
            AddPlcStatusText = NewPlcNameError ?? NewPlcMaxUnitError ?? NewPlcPortError;
            return;
        }

        var name = NewPlcName.Trim();
        int.TryParse(NewPlcMaxUnitText.Trim(), out var maxUnit);
        var host = string.IsNullOrWhiteSpace(NewPlcHost) ? "127.0.0.1" : NewPlcHost.Trim();
        var port = 0;
        var portName = string.Empty;
        var baudRate = 0;
        if (NewPlcIsTcp)
        {
            int.TryParse(NewPlcPort.Trim(), out port);
        }
        else
        {
            portName = NewPlcPortName.Trim();
            if (portName.Length == 0)
            {
                AddPlcStatusText = LangStrings.Get("Sim_InvalidPortName");
                return;
            }

            if (!int.TryParse(NewPlcBaudRate.Trim(), out baudRate) || baudRate < 1)
            {
                AddPlcStatusText = LangStrings.Get("Sim_InvalidBaud");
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
        AddPlcStatusText = LangStrings.Get("Sim_PlcAdded");
        RefreshNewPlcValidation();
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
    [NotifyPropertyChangedFor(nameof(CanAddPoints))]
    public partial VirtualPlcViewModel? PointTargetPlc { get; set; }

    /// <summary>点位从站号文本（1-247；从站存储不存在时自动创建）</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PointSlaveIdError))]
    [NotifyPropertyChangedFor(nameof(CanAddPoints))]
    public partial string PointSlaveIdText { get; set; } = "1";

    /// <summary>区类型下拉索引</summary>
    [ObservableProperty]
    public partial int PointAreaIndex { get; set; } = 2;

    /// <summary>点位数据类型（位区固定 Bool，寄存器区默认 Int16）</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PointTypeError))]
    [NotifyPropertyChangedFor(nameof(CanAddPoints))]
    public partial RegisterDataType PointDataType { get; set; } = RegisterDataType.Int16;

    /// <summary>点位名称输入（可选；批量添加按 名称-序号 展开）</summary>
    [ObservableProperty]
    public partial string PointNameText { get; set; } = string.Empty;

    /// <summary>批量添加起始地址文本</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PointStartError))]
    [NotifyPropertyChangedFor(nameof(CanAddPoints))]
    public partial string PointStartText { get; set; } = "0";

    /// <summary>批量添加数量文本（每个元素生成一个独立点位）</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PointCountError))]
    [NotifyPropertyChangedFor(nameof(CanAddPoints))]
    public partial string PointCountText { get; set; } = "10";

    /// <summary>添加点位：从站号行内错误（1-247；通过为 null）</summary>
    public string? PointSlaveIdError
        => byte.TryParse(PointSlaveIdText.Trim(), out var unitId) && unitId is >= 1 and <= 247
            ? null
            : LangStrings.Format("Val_SlaveIdRange", 1, 247);

    /// <summary>添加点位：起始地址行内错误（通过为 null）</summary>
    public string? PointStartError
        => ushort.TryParse(PointStartText.Trim(), out _) ? null : LangStrings.Get("Val_AddressRange");

    /// <summary>添加点位：数量行内错误（通过为 null）</summary>
    public string? PointCountError
        => ushort.TryParse(PointCountText.Trim(), out var count) && count > 0 ? null : LangStrings.Get("Val_CountRange");

    /// <summary>添加点位：数据类型与区类型是否匹配（位区仅 Bool、寄存器区不支持 Bool；通过为 null）</summary>
    public string? PointTypeError
    {
        get
        {
            var area = VirtualPlcViewModel.AreaOptions[Math.Clamp(PointAreaIndex, 0, VirtualPlcViewModel.AreaOptions.Count - 1)];
            var isBitArea = area is ModbusFunctionCode.ReadCoils or ModbusFunctionCode.ReadDiscreteInputs;
            return isBitArea != (PointDataType == RegisterDataType.Bool) ? LangStrings.Get("Mon_TypeMismatch") : null;
        }
    }

    /// <summary>添加点位表单是否可提交（已选目标 PLC 且各字段行内校验通过）</summary>
    public bool CanAddPoints
        => PointTargetPlc is not null
           && PointSlaveIdError is null
           && PointStartError is null
           && PointCountError is null
           && PointTypeError is null;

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

        // 数据类型未变化时（如从线圈切到离散输入）仍要刷新类型匹配校验
        OnPropertyChanged(nameof(PointTypeError));
        OnPropertyChanged(nameof(CanAddPoints));
    }

    /// <summary>向选中的虚拟 PLC 批量添加持久化点位</summary>
    [RelayCommand]
    private void AddPointsToPlc()
    {
        PointStatusText = null;

        var target = PointTargetPlc;
        if (target is null)
        {
            PointStatusText = LangStrings.Get("Sim_NoTarget");
            return;
        }

        // 行内校验与提交同源：任一字段未通过即拒绝，文案与桌面既有提示一致
        if (PointSlaveIdError is not null || PointStartError is not null || PointCountError is not null)
        {
            PointStatusText = LangStrings.Get("Sim_PointInvalid");
            return;
        }

        byte.TryParse(PointSlaveIdText.Trim(), out var unitId);
        ushort.TryParse(PointStartText.Trim(), out var start);
        ushort.TryParse(PointCountText.Trim(), out var count);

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

    /// <summary>语言热切换后刷新卡片、写入选项、脚本草稿与计算文案</summary>
    protected override void OnCultureChangedCore()
    {
        foreach (var plc in Plcs)
        {
            plc.RefreshLocalization();
        }

        foreach (var option in WritePointOptions)
        {
            option.RefreshLocalization();
        }

        SelectedScriptPoint?.RefreshLocalization();
        TotalStatusText = LangStrings.Format("Sim_TotalStatus", Plcs.Count(p => p.IsRunning), Plcs.Count);
        OnPropertyChanged(nameof(TagFilterSummary));
        OnPropertyChanged(nameof(NewWriteStepValuePlaceholder));
    }

    /// <summary>写入值输入提示；Bool 点位提示可接受的文本</summary>
    public string NewWriteStepValuePlaceholder => SelectedWritePoint?.Row.IsBit == true
        ? LangStrings.Get("Sim_BoolValuePlaceholder")
        : LangStrings.Get("Sim_WriteValuePlaceholder");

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
            WriteScriptStatusText = LangStrings.Get("Sim_ScriptNameRequired");
            return;
        }

        if (WriteScripts.Any(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            WriteScriptStatusText = LangStrings.Get("Sim_ScriptNameExists");
            return;
        }

        var script = new SimulatorWriteScriptViewModel(this, new SimulatorWriteScriptConfig { Name = name });
        WriteScripts.Add(script);
        SelectedWriteScript = script;
        NewWriteScriptName = string.Empty;
        OnPropertyChanged(nameof(HasWriteScripts));
        WriteScriptStatusText = LangStrings.Get("Sim_ScriptAdded");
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
            LangStrings.Get("Sim_DeleteScriptTitle"),
            LangStrings.Format("Sim_DeleteScriptMessage", script.Name));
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
        WriteScriptStatusText = LangStrings.Get("Sim_ScriptRemoved");
        RaiseProjectChanged();
    }

    /// <summary>向当前脚本添加选中的点位；添加前按目标 PLC 的类型与字序校验写入值</summary>
    [RelayCommand]
    private void AddWriteStep()
    {
        WriteScriptStatusText = null;
        if (SelectedWriteScript is null)
        {
            WriteScriptStatusText = LangStrings.Get("Sim_NoScript");
            return;
        }

        if (SelectedWritePoint is null)
        {
            WriteScriptStatusText = LangStrings.Get("Sim_NoWritePoint");
            return;
        }

        var point = SelectedWritePoint;
        var valueText = NewWriteStepValueText.Trim();
        var isValid = point.Row.IsBit
            ? RegisterPanelParse.TryParseBool(valueText, out _)
            : SimulatorTypedValue.Encode(valueText, point.Plc.WordOrder, point.Row.DataType) is not null;
        if (!isValid)
        {
            WriteScriptStatusText = LangStrings.Get("Sim_ScriptNewValueInvalid");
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
            WriteScriptStatusText = LangStrings.Get("Sim_NoScript");
            return;
        }

        if (script.Steps.Count == 0)
        {
            WriteScriptStatusText = LangStrings.Get("Sim_ScriptNoSteps");
            return;
        }

        var prepared = new List<PreparedWriteStep>();
        foreach (var step in script.Steps)
        {
            var stepVm = (SimulatorWriteStepViewModel)step;
            var point = FindWritePoint(stepVm.Config);
            if (point is null)
            {
                WriteScriptStatusText = LangStrings.Format("Sim_ScriptPointMissing", stepVm.Sequence);
                return;
            }

            if (point.Row.IsBit)
            {
                if (!RegisterPanelParse.TryParseBool(stepVm.ValueText, out var boolValue))
                {
                    WriteScriptStatusText = LangStrings.Format("Sim_ScriptStepValueInvalid", stepVm.Sequence);
                    return;
                }

                prepared.Add(new PreparedWriteStep(point, boolValue, []));
            }
            else
            {
                var words = SimulatorTypedValue.Encode(stepVm.ValueText, point.Plc.WordOrder, stepVm.Config.DataType);
                if (words is null)
                {
                    WriteScriptStatusText = LangStrings.Format("Sim_ScriptStepValueInvalid", stepVm.Sequence);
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
                    item.Point.Plc.ApplyScriptValue(item.Point.Row, item.BoolValue);
                }
                else
                {
                    item.Point.Plc.ApplyScriptValue(item.Point.Row, item.Words);
                }
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException)
        {
            WriteScriptStatusText = LangStrings.Format("Sim_ScriptPartialFailed", script.Name, ex.Message);
            RaiseProjectChanged();
            return;
        }

        WriteScriptStatusText = null;
        RaiseProjectChanged();
    }

    private static (string ServerName, byte Unit, ModbusFunctionCode Area, RegisterDataType Type, ushort Address) GetPointKey(
        SimulatorWritePointViewModel point)
        => (point.Plc.Name, point.Row.SlaveId, point.Row.FunctionCode, point.Row.DataType, point.Row.Address);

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

    /// <summary>点位脚本弹框是否打开</summary>
    [ObservableProperty]
    public partial bool IsPointScriptDialogOpen { get; set; }

    /// <summary>当前编辑的点位脚本草稿</summary>
    [ObservableProperty]
    public partial PointScriptEditorViewModel? SelectedScriptPoint { get; set; }

    /// <summary>打开点位脚本弹框</summary>
    [RelayCommand]
    private void OpenPointScript(SimulatorRegisterRow? row)
    {
        if (row is null)
        {
            return;
        }

        var plc = Plcs.FirstOrDefault(p => p.Rows.Contains(row));
        if (plc is null)
        {
            return;
        }

        var point = plc.ExportConfig().Points.FirstOrDefault(p =>
            p.UnitId == row.SlaveId
            && p.FunctionCode == row.FunctionCode
            && p.DataType == row.DataType
            && p.Address == row.Address);
        if (point is null)
        {
            return;
        }

        SelectedScriptPoint = new PointScriptEditorViewModel(
            this,
            plc,
            row,
            point,
            () =>
            {
                IsPointScriptDialogOpen = false;
                SelectedScriptPoint = null;
            });
        IsPointScriptDialogOpen = true;
    }

    /// <summary>保存点位脚本并立即重建运行时</summary>
    public void ApplyPointScript(
        VirtualPlcViewModel plc,
        SimulatedPointConfig point,
        SimulatedPointScriptConfig? script)
    {
        point.Script = script;
        plc.RefreshPointScripts();
        RaiseProjectChanged();
    }

    /// <summary>通知外壳保存工程</summary>
    public void RaiseProjectChanged()
        => ProjectChanged?.Invoke(this, EventArgs.Empty);

    public override void Dispose()
    {
        foreach (var plc in Plcs)
        {
            plc.Dispose();
        }

        base.Dispose();
    }

    #endregion
}
