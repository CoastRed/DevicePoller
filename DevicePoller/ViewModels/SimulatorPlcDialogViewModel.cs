using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using DevicePoller.Localization;

namespace DevicePoller.ViewModels;

/// <summary>新建虚拟 PLC 对话框中的数据区段编辑行</summary>
public sealed partial class SimulatorPlcDialogSegment : ViewModelBase
{
    private readonly Action<SimulatorPlcDialogSegment> _remove;

    /// <summary>移除自身命令（由对话框注入删除逻辑）</summary>
    public RelayCommand RemoveCommand { get; }

    /// <summary>从站号文本（1-247）</summary>
    [ObservableProperty]
    public partial string SlaveIdText { get; set; } = "1";

    /// <summary>区类型下拉索引（对应四区顺序）</summary>
    [ObservableProperty]
    public partial int AreaIndex { get; set; } = 2;

    /// <summary>起始地址文本</summary>
    [ObservableProperty]
    public partial string StartText { get; set; } = string.Empty;

    /// <summary>数量文本</summary>
    [ObservableProperty]
    public partial string CountText { get; set; } = string.Empty;

    public SimulatorPlcDialogSegment(Action<SimulatorPlcDialogSegment> remove)
    {
        _remove = remove;
        RemoveCommand = new RelayCommand(() => _remove(this));
    }
}

/// <summary>
/// 新建虚拟 PLC 对话框：协议（TCP/RTU）+ 各自参数 + 数据顺序 + 多数据区段
/// 名称与端口做全局唯一校验（外部传入已有集合）；区段按从站号自动归组生成从站
/// </summary>
public sealed partial class SimulatorPlcDialogViewModel : ViewModelBase
{
    #region 字段与构造

    private readonly IReadOnlyList<string> _existingNames;
    private readonly IReadOnlyList<int> _existingPorts;

    /// <summary>确认后携带的结果（取消时为 null）</summary>
    public SimulatedServerConfig? Result { get; private set; }

    /// <summary>校验通过请求关闭（窗口层订阅并携带 Result 关闭）</summary>
    public event EventHandler? ConfirmRequested;

    /// <summary>取消请求关闭</summary>
    public event EventHandler? CancelRequested;

    /// <summary>新建虚拟 PLC：携带已有名称 / 端口 / 标签用于唯一性与建议</summary>
    public SimulatorPlcDialogViewModel(
        IReadOnlyList<string> existingNames,
        IReadOnlyList<int> existingPorts,
        IReadOnlyList<string> existingTags)
    {
        _existingNames = existingNames;
        _existingPorts = existingPorts;
        TagSuggestions = [.. existingTags];
    }

    #endregion

    #region 可观察属性与选项

    [ObservableProperty]
    public partial string Name { get; set; } = string.Empty;

    /// <summary>标签文本（逗号分隔）</summary>
    [ObservableProperty]
    public partial string TagsText { get; set; } = string.Empty;

    /// <summary>已有标签候选</summary>
    public ObservableCollection<string> TagSuggestions { get; }

    /// <summary>已有标签建议选中项（追加到输入框）</summary>
    [ObservableProperty]
    public partial string? SelectedTagSuggestion { get; set; }

    partial void OnSelectedTagSuggestionChanged(string? value)
    {
        // 选中已有标签后追加到输入框，避免覆盖已输入内容
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        var tags = ParseTags(TagsText);
        if (!tags.Contains(value, StringComparer.Ordinal))
        {
            tags.Add(value);
        }

        TagsText = string.Join(',', tags);
        SelectedTagSuggestion = null;
    }

    /// <summary>协议显示名（下拉，默认 Modbus Tcp）</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Protocol))]
    [NotifyPropertyChangedFor(nameof(IsTcp))]
    [NotifyPropertyChangedFor(nameof(IsRtu))]
    public partial string ProtocolDisplay { get; set; } = ModbusTransportDisplay.Tcp;

    /// <summary>TCP 绑定地址（留空提交时默认 127.0.0.1）</summary>
    [ObservableProperty]
    public partial string Host { get; set; } = "127.0.0.1";

    /// <summary>TCP 端口（默认 502）</summary>
    [ObservableProperty]
    public partial string Port { get; set; } = "502";

    /// <summary>RTU 串口名</summary>
    [ObservableProperty]
    public partial string PortName { get; set; } = "COM1";

    /// <summary>RTU 波特率（默认 9600）</summary>
    [ObservableProperty]
    public partial string BaudRate { get; set; } = "9600";

    /// <summary>RTU 校验位</summary>
    [ObservableProperty]
    public partial SerialParity Parity { get; set; } = SerialParity.None;

    /// <summary>RTU 停止位</summary>
    [ObservableProperty]
    public partial SerialStopBits StopBits { get; set; } = SerialStopBits.One;

    /// <summary>多寄存器排列方式（默认 ABCD 标准大端）</summary>
    [ObservableProperty]
    public partial RegisterWordOrder WordOrder { get; set; } = RegisterWordOrder.ABCD;

    /// <summary>错误信息</summary>
    [ObservableProperty]
    public partial string ErrorMessage { get; set; } = string.Empty;

    /// <summary>数据区段编辑行</summary>
    public ObservableCollection<SimulatorPlcDialogSegment> Segments { get; } = [];

    /// <summary>是否存在区段编辑行（表头显隐）</summary>
    public bool HasSegments => Segments.Count > 0;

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

    /// <summary>ComboBox 选项：区类型（与卡片一致的四区顺序）</summary>
    public static IReadOnlyList<ModbusFunctionCode> AreaOptions => VirtualPlcViewModel.AreaOptions;

    #endregion

    #region 计算属性

    /// <summary>协议枚举（由显示名映射）</summary>
    public ModbusTransport Protocol => ModbusTransportDisplay.ToTransport(ProtocolDisplay);

    /// <summary>TCP 参数区显隐</summary>
    public bool IsTcp => Protocol == ModbusTransport.Tcp;

    /// <summary>RTU 参数区显隐</summary>
    public bool IsRtu => Protocol == ModbusTransport.Rtu;

    #endregion

    #region 命令

    /// <summary>添加一条数据区段编辑行</summary>
    [RelayCommand]
    private void AddSegment()
    {
        Segments.Add(new SimulatorPlcDialogSegment(row =>
        {
            Segments.Remove(row);
            OnPropertyChanged(nameof(HasSegments));
        }));
        OnPropertyChanged(nameof(HasSegments));
    }

    /// <summary>移除数据区段编辑行（由行内命令回调）</summary>
    private void RemoveSegment(SimulatorPlcDialogSegment row) => Segments.Remove(row);

    [RelayCommand]
    private void Confirm()
    {
        ErrorMessage = string.Empty;

        var name = Name.Trim();
        if (name.Length == 0)
        {
            ErrorMessage = Strings.Get("Sim_PlcNameRequired");
            return;
        }

        if (_existingNames.Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)))
        {
            ErrorMessage = Strings.Get("Sim_PlcNameExists");
            return;
        }

        var host = string.IsNullOrWhiteSpace(Host) ? "127.0.0.1" : Host.Trim();
        var port = 0;
        var portName = string.Empty;
        var baudRate = 0;
        if (IsTcp)
        {
            if (!int.TryParse(Port.Trim(), out port) || port is < 1 or > 65535)
            {
                ErrorMessage = Strings.Get("Sim_PortInvalid");
                return;
            }

            if (_existingPorts.Contains(port))
            {
                ErrorMessage = Strings.Get("Sim_PortExists");
                return;
            }
        }
        else
        {
            portName = PortName.Trim();
            if (portName.Length == 0)
            {
                ErrorMessage = Strings.Get("Sim_InvalidPortName");
                return;
            }

            if (!int.TryParse(BaudRate.Trim(), out baudRate) || baudRate < 1)
            {
                ErrorMessage = Strings.Get("Sim_InvalidBaud");
                return;
            }
        }

        // 数据区段逐行解析：从站 1-247，同从站同类型内不允许重叠
        var slaves = new List<SimulatedSlaveConfig>();
        foreach (var row in Segments)
        {
            if (!byte.TryParse(row.SlaveIdText.Trim(), out var unitId)
                || unitId is < 1 or > 247
                || !ushort.TryParse(row.StartText.Trim(), out var start)
                || !ushort.TryParse(row.CountText.Trim(), out var count)
                || !SimulatorSegments.IsValid(start, count))
            {
                ErrorMessage = Strings.Get("Sim_SegmentInvalid");
                return;
            }

            var area = AreaOptions[Math.Clamp(row.AreaIndex, 0, AreaOptions.Count - 1)];
            var slave = slaves.FirstOrDefault(s => s.UnitId == unitId);
            if (slave is null)
            {
                slave = new SimulatedSlaveConfig { UnitId = unitId };
                slaves.Add(slave);
            }

            var candidate = SegmentRange.FromCount(start, count);
            var existingRanges = slave.Segments
                .Where(s => s.FunctionCode == area)
                .Select(s => SegmentRange.FromCount(s.Start, s.Count));
            if (SimulatorSegments.AnyOverlap(existingRanges, candidate))
            {
                ErrorMessage = Strings.Get("Sim_SegmentOverlap");
                return;
            }

            slave.Segments.Add(new SimulatedSegmentConfig
            {
                FunctionCode = area,
                Start = start,
                Count = count,
            });
        }

        Result = new SimulatedServerConfig
        {
            Name = name,
            Tags = ParseTags(TagsText),
            Protocol = Protocol,
            Host = host,
            Port = port,
            PortName = portName,
            BaudRate = baudRate,
            Parity = Parity,
            StopBits = StopBits,
            WordOrder = WordOrder,
            Slaves = slaves,
        };
        ConfirmRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void Cancel()
        => CancelRequested?.Invoke(this, EventArgs.Empty);

    private static List<string> ParseTags(string text)
        => text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal)
            .ToList();

    #endregion
}
