using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Modbus;
using DevicePoller.Core.Polling;
using DevicePoller.Localization;
using DevicePoller.ViewModels.Base;

namespace DevicePoller.ViewModels.Dialogs;

/// <summary>对话框结果：连接名、分组与参数</summary>
public sealed record ConnectionDialogResult(
    string Name,
    string Group,
    ModbusConnectionSettings Settings,
    bool IsReadOnly = false,
    bool MergeReads = true,
    int MergeGap = 0);

/// <summary>
/// 新建/编辑连接对话框：传输默认 Modbus Tcp、地址默认 127.0.0.1、端口默认 502、超时默认 1s
/// 地址留空提交时自动使用默认值
/// </summary>
public sealed partial class ConnectionDialogViewModel : ViewModelBase
{
    #region 字段与构造

    // 现有分组列表（下拉可选项，来自全部连接）
    private readonly IReadOnlyList<string> _existingGroups;

    /// <summary>是否为编辑既有连接模式</summary>
    public bool IsEditMode { get; }

    /// <summary>弹窗标题（新建连接 / 编辑连接）</summary>
    public string DialogTitle => LangStrings.Get(IsEditMode ? "Dialog_EditConnection" : "Main_AddConnection");

    /// <summary>确认后携带的结果（取消时为 null）</summary>
    public ConnectionDialogResult? Result { get; private set; }

    /// <summary>校验通过请求关闭（窗口层订阅并携带 Result 关闭）</summary>
    public event EventHandler? ConfirmRequested;

    /// <summary>取消请求关闭</summary>
    public event EventHandler? CancelRequested;

    /// <summary>新建连接：携带现有分组列表供下拉选择</summary>
    public ConnectionDialogViewModel(string defaultName, IReadOnlyList<string> existingGroups)
        : this(defaultName, new ModbusConnectionSettings(), string.Empty, existingGroups, isEditMode: false)
    {
    }

    /// <summary>编辑连接：预填既有参数与分组</summary>
    public ConnectionDialogViewModel(string defaultName, ModbusConnectionSettings settings, string group, IReadOnlyList<string> existingGroups)
        : this(defaultName, settings, group, existingGroups, isEditMode: true)
    {
    }

    private ConnectionDialogViewModel(
        string defaultName,
        ModbusConnectionSettings settings,
        string group,
        IReadOnlyList<string> existingGroups,
        bool isEditMode)
    {
        IsEditMode = isEditMode;
        Name = defaultName;
        Group = group ?? string.Empty;
        _existingGroups = existingGroups ?? [];
        TransportDisplay = ModbusTransportDisplay.From(settings.Transport);
        Host = settings.Host;
        Port = settings.Port.ToString();
        PortName = settings.PortName;
        BaudRate = settings.BaudRate.ToString();
        Parity = settings.Parity;
        StopBits = settings.StopBits;
        TimeoutMilliseconds = settings.TimeoutMilliseconds.ToString();
        WordOrder = settings.RegisterWordOrder;
    }

    #endregion

    #region 可观察属性与选项

    [ObservableProperty]
    public partial string Name { get; set; }

    /// <summary>所属分组名（可手输，也可下拉选择；留空表示未分组）</summary>
    [ObservableProperty]
    public partial string Group { get; set; } = string.Empty;

    /// <summary>传输类型显示名（分段切换，默认 Modbus Tcp）</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Transport))]
    [NotifyPropertyChangedFor(nameof(UsesNetwork))]
    [NotifyPropertyChangedFor(nameof(IsRtu))]
    public partial string TransportDisplay { get; set; }

    /// <summary>主机地址（留空提交时默认 127.0.0.1）</summary>
    [ObservableProperty]
    public partial string Host { get; set; } = string.Empty;

    /// <summary>端口（默认 502）</summary>
    [ObservableProperty]
    public partial string Port { get; set; } = "502";

    [ObservableProperty]
    public partial string PortName { get; set; } = "COM1";

    [ObservableProperty]
    public partial string BaudRate { get; set; } = "9600";

    [ObservableProperty]
    public partial SerialParity Parity { get; set; } = SerialParity.None;

    [ObservableProperty]
    public partial SerialStopBits StopBits { get; set; } = SerialStopBits.One;

    /// <summary>多寄存器排列方式（默认 ABCD 标准大端）</summary>
    [ObservableProperty]
    public partial RegisterWordOrder WordOrder { get; set; } = RegisterWordOrder.ABCD;

    /// <summary>轮询时合并相邻点位</summary>
    [ObservableProperty]
    public partial bool MergeReads { get; set; } = true;

    /// <summary>合并时允许跨过的地址数</summary>
    [ObservableProperty]
    public partial string MergeGap { get; set; } = "0";

    /// <summary>合并间隙输入是否触发校验错误</summary>
    [ObservableProperty]
    public partial bool HasMergeGapError { get; set; }

    partial void OnMergeGapChanged(string value) => HasMergeGapError = false;

    /// <summary>只读模式（禁止写入）</summary>
    [ObservableProperty]
    public partial bool IsReadOnly { get; set; }

    /// <summary>超时（毫秒，默认 1000）</summary>
    [ObservableProperty]
    public partial string TimeoutMilliseconds { get; set; } = "1000";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string ErrorMessage { get; set; } = string.Empty;

    /// <summary>名称输入是否触发校验错误</summary>
    [ObservableProperty]
    public partial bool HasNameError { get; set; }

    /// <summary>端口输入是否触发校验错误</summary>
    [ObservableProperty]
    public partial bool HasPortError { get; set; }

    /// <summary>波特率输入是否触发校验错误</summary>
    [ObservableProperty]
    public partial bool HasBaudRateError { get; set; }

    /// <summary>超时输入是否触发校验错误</summary>
    [ObservableProperty]
    public partial bool HasTimeoutError { get; set; }

    /// <summary>选项：传输类型显示名</summary>
    public static string[] TransportDisplayOptions { get; } = ModbusTransportDisplay.All;

    /// <summary>ComboBox 选项：校验位</summary>
    public static SerialParity[] ParityOptions { get; } = [SerialParity.None, SerialParity.Even, SerialParity.Odd];

    /// <summary>ComboBox 选项：停止位</summary>
    public static SerialStopBits[] StopBitsOptions { get; } = [SerialStopBits.One, SerialStopBits.Two];

    /// <summary>ComboBox 选项：寄存器排列方式</summary>
    public static RegisterWordOrder[] WordOrderOptions { get; } = [RegisterWordOrder.ABCD, RegisterWordOrder.BADC, RegisterWordOrder.CDAB, RegisterWordOrder.DCBA];

    /// <summary>ComboBox 选项：现有分组（也可手动输入新分组名）</summary>
    public IReadOnlyList<string> GroupOptions => _existingGroups;

    #endregion

    #region 计算属性

    /// <summary>传输类型枚举（由显示名映射）</summary>
    public ModbusTransport Transport => ModbusTransportDisplay.ToTransport(TransportDisplay);

    /// <summary>地址 / 端口参数区显隐（Tcp 与 Rtu over Tcp）</summary>
    public bool UsesNetwork => Transport != ModbusTransport.Rtu;

    /// <summary>RTU 参数区显隐</summary>
    public bool IsRtu => Transport == ModbusTransport.Rtu;

    /// <summary>是否存在校验错误提示</summary>
    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    #endregion

    #region 命令

    [RelayCommand]
    private void Confirm()
    {
        ClearErrors();

        if (string.IsNullOrWhiteSpace(Name))
        {
            HasNameError = true;
            ErrorMessage = LangStrings.Get("Dialog_NameRequired");
            return;
        }

        var portOk = int.TryParse(Port, out var portValue);
        var baudOk = int.TryParse(BaudRate, out var baudValue);
        var timeoutOk = int.TryParse(TimeoutMilliseconds, out var timeoutValue);
        if (!portOk || !baudOk || !timeoutOk)
        {
            HasPortError = !portOk;
            HasBaudRateError = !baudOk;
            HasTimeoutError = !timeoutOk;
            ErrorMessage = LangStrings.Get("Status_InvalidParams");
            return;
        }

        var mergeGap = 0;
        if (MergeReads && (!int.TryParse(MergeGap, out mergeGap) || mergeGap is < 0 or >= PollPlanner.MaxRegistersPerRequest))
        {
            HasMergeGapError = true;
            ErrorMessage = LangStrings.Get("Status_InvalidParams");
            return;
        }

        Result = new ConnectionDialogResult(
            Name.Trim(),
            string.IsNullOrWhiteSpace(Group) ? string.Empty : Group.Trim(),
            new ModbusConnectionSettings
            {
                Transport = Transport,
                Host = string.IsNullOrWhiteSpace(Host) ? "127.0.0.1" : Host.Trim(),
                Port = portValue,
                PortName = string.IsNullOrWhiteSpace(PortName) ? "COM1" : PortName.Trim(),
                BaudRate = baudValue,
                Parity = Parity,
                StopBits = StopBits,
                TimeoutMilliseconds = timeoutValue,
                RegisterWordOrder = WordOrder,
            },
            IsReadOnly,
            MergeReads,
            mergeGap);
        ConfirmRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void Cancel()
        => CancelRequested?.Invoke(this, EventArgs.Empty);

    #endregion

    #region 私有辅助

    private void ClearErrors()
    {
        ErrorMessage = string.Empty;
        HasNameError = false;
        HasPortError = false;
        HasBaudRateError = false;
        HasTimeoutError = false;
        HasMergeGapError = false;
    }

    partial void OnNameChanged(string value) => HasNameError = false;

    partial void OnPortChanged(string value) => HasPortError = false;

    partial void OnBaudRateChanged(string value) => HasBaudRateError = false;

    partial void OnTimeoutMillisecondsChanged(string value) => HasTimeoutError = false;

    #endregion
}