using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Messaging;
using DevicePoller.Core.Serial;
using DevicePoller.Localization;
using DevicePoller.ViewModels.Base;

namespace DevicePoller.ViewModels.Dialogs;

/// <summary>新建串口调试会话弹窗结果</summary>
public sealed record SerialSessionDialogResult(
    string Name,
    string Group,
    SerialSessionSettings Settings,
    IReadOnlyList<SocketPresetMessageConfig> PresetMessages);

/// <summary>新建串口调试会话对话框（创建后锁定连接核心参数，支持复制已有会话预填）</summary>
public sealed partial class SerialSessionDialogViewModel : ViewModelBase
{
    #region 字段与构造

    private readonly ISerialPortEnumerator _portEnumerator;
    private readonly IReadOnlyList<SocketPresetMessageConfig> _initialPresets;

    /// <summary>确认后携带的结果（取消时为 null）</summary>
    public SerialSessionDialogResult? Result { get; private set; }

    /// <summary>校验通过请求关闭</summary>
    public event EventHandler? ConfirmRequested;

    /// <summary>取消请求关闭</summary>
    public event EventHandler? CancelRequested;

    public SerialSessionDialogViewModel(
        ISerialPortEnumerator? portEnumerator = null,
        SerialSessionConfig? copyFrom = null)
    {
        _portEnumerator = portEnumerator ?? new SystemSerialPortEnumerator();
        _initialPresets = copyFrom?.PresetMessages
            .Select(static preset => new SocketPresetMessageConfig
            {
                Name = preset.Name,
                Content = preset.Content,
                UseHex = preset.UseHex,
                ScriptType = preset.ScriptType,
                Enabled = preset.Enabled,
                IntervalMilliseconds = preset.IntervalMilliseconds,
                MatchType = preset.MatchType,
                MatchPattern = preset.MatchPattern,
                GroupMatchRules = preset.GroupMatchRules,
                MatchLengthEnabled = preset.MatchLengthEnabled,
                MatchLength = preset.MatchLength,
                ChecksumMode = preset.ChecksumMode,
                TerminatorMode = preset.TerminatorMode,
                CustomSuffix = preset.CustomSuffix,
                ReplyDelayMilliseconds = preset.ReplyDelayMilliseconds,
            })
            .ToArray() ?? [];

        var initialSettings = copyFrom?.Settings ?? new SerialSessionSettings();
        Name = string.IsNullOrWhiteSpace(copyFrom?.Name) ? string.Empty : copyFrom.Name + " - 副本";
        Group = copyFrom?.Group ?? string.Empty;
        PortName = initialSettings.PortName;
        BaudRateText = initialSettings.BaudRate.ToString(CultureInfo.InvariantCulture);
        DataBits = initialSettings.DataBits;
        Parity = initialSettings.Parity;
        StopBits = initialSettings.StopBits;
        Handshake = initialSettings.Handshake;
        DtrEnable = initialSettings.DtrEnable;
        RtsEnable = initialSettings.RtsEnable;
        TextEncoding = initialSettings.TextEncoding;
        FrameMode = initialSettings.FrameMode;
        FrameTimeoutMilliseconds = initialSettings.FrameTimeoutMilliseconds;
        AutoReconnect = initialSettings.AutoReconnect;
        ErrorMessage = string.Empty;

        RefreshPorts();
        if (string.IsNullOrWhiteSpace(PortName) && AvailablePorts.Count > 0)
        {
            SelectedPort = AvailablePorts[0];
            PortName = AvailablePorts[0].PortName;
        }
    }

    #endregion

    #region 可观察属性

    /// <summary>当前枚举到的系统可用串口列表</summary>
    public ObservableCollection<SerialPortInfo> AvailablePorts { get; } = [];

    /// <summary>下拉框选中的系统串口</summary>
    [ObservableProperty]
    public partial SerialPortInfo? SelectedPort { get; set; }

    /// <summary>会话名称（可留空，由宿主自动补默认名）</summary>
    [ObservableProperty]
    public partial string Name { get; set; }

    /// <summary>所属分组名（可选）</summary>
    [ObservableProperty]
    public partial string Group { get; set; }

    /// <summary>串口名称（可下拉选取或手工输入）</summary>
    [ObservableProperty]
    public partial string PortName { get; set; }

    /// <summary>波特率输入文本（支持预设和自定义正整数）</summary>
    [ObservableProperty]
    public partial string BaudRateText { get; set; }

    /// <summary>数据位（5/6/7/8）</summary>
    [ObservableProperty]
    public partial int DataBits { get; set; }

    /// <summary>校验位</summary>
    [ObservableProperty]
    public partial SerialPortParity Parity { get; set; }

    /// <summary>停止位</summary>
    [ObservableProperty]
    public partial SerialPortStopBits StopBits { get; set; }

    /// <summary>流控方式</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRtsEditable))]
    public partial SerialHandshake Handshake { get; set; }

    /// <summary>初始 DTR 电平</summary>
    [ObservableProperty]
    public partial bool DtrEnable { get; set; }

    /// <summary>初始 RTS 电平</summary>
    [ObservableProperty]
    public partial bool RtsEnable { get; set; }

    /// <summary>初始文本字符编码</summary>
    [ObservableProperty]
    public partial TextEncodingKind TextEncoding { get; set; }

    /// <summary>初始分帧模式</summary>
    [ObservableProperty]
    public partial SerialFrameMode FrameMode { get; set; }

    /// <summary>初始帧超时毫秒</summary>
    [ObservableProperty]
    public partial int FrameTimeoutMilliseconds { get; set; }

    /// <summary>是否开启断线自动重连</summary>
    [ObservableProperty]
    public partial bool AutoReconnect { get; set; }

    /// <summary>校验错误信息</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string ErrorMessage { get; set; }

    /// <summary>端口输入是否触发校验错误</summary>
    [ObservableProperty]
    public partial bool HasPortError { get; set; }

    /// <summary>波特率输入是否触发校验错误</summary>
    [ObservableProperty]
    public partial bool HasBaudRateError { get; set; }

    #endregion

    #region 计算属性与静态选项

    /// <summary>预设标准波特率文本选项</summary>
    public static IReadOnlyList<string> StandardBaudRateOptions { get; } =
        SerialSessionSettings.StandardBaudRates
            .Select(static b => b.ToString(CultureInfo.InvariantCulture))
            .ToArray();

    /// <summary>数据位选项</summary>
    public static IReadOnlyList<int> DataBitsOptions => SerialSessionSettings.StandardDataBits;

    /// <summary>校验位选项</summary>
    public static IReadOnlyList<SerialPortParity> ParityOptions { get; } =
        [SerialPortParity.None, SerialPortParity.Odd, SerialPortParity.Even, SerialPortParity.Mark, SerialPortParity.Space];

    /// <summary>停止位选项</summary>
    public static IReadOnlyList<SerialPortStopBits> StopBitsOptions { get; } =
        [SerialPortStopBits.One, SerialPortStopBits.OnePointFive, SerialPortStopBits.Two];

    /// <summary>流控选项</summary>
    public static IReadOnlyList<SerialHandshake> HandshakeOptions { get; } =
        [SerialHandshake.None, SerialHandshake.RequestToSend, SerialHandshake.XOnXOff, SerialHandshake.RequestToSendXOnXOff];

    /// <summary>文本编码选项</summary>
    public static IReadOnlyList<TextEncodingKind> TextEncodingOptions { get; } =
        [TextEncodingKind.Utf8, TextEncodingKind.Gbk, TextEncodingKind.Ascii];

    /// <summary>硬件流控开启时禁用手动 RTS 开关</summary>
    public bool IsRtsEditable => Handshake is not (SerialHandshake.RequestToSend or SerialHandshake.RequestToSendXOnXOff);

    /// <summary>是否存在校验错误</summary>
    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    /// <summary>是否未检测到系统可用串口</summary>
    public bool HasNoAvailablePorts => AvailablePorts.Count == 0;

    #endregion

    #region 命令与联动

    /// <summary>刷新系统可用串口列表</summary>
    [RelayCommand]
    private void RefreshPorts()
    {
        var currentPort = PortName.Trim();
        AvailablePorts.Clear();
        foreach (var port in _portEnumerator.GetPorts())
        {
            AvailablePorts.Add(port);
        }

        SelectedPort = AvailablePorts.FirstOrDefault(p =>
            string.Equals(p.PortName, currentPort, StringComparison.OrdinalIgnoreCase));
        OnPropertyChanged(nameof(HasNoAvailablePorts));
    }

    /// <summary>校验并确认新建串口会话</summary>
    [RelayCommand]
    private void Confirm()
    {
        ClearErrors();

        var portName = PortName.Trim();
        if (string.IsNullOrWhiteSpace(portName))
        {
            HasPortError = true;
            ErrorMessage = LangStrings.Get("Serial_ErrPortRequired");
            return;
        }

        if (!int.TryParse(BaudRateText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var baudRate)
            || baudRate is < SerialSessionSettings.MinBaudRate or > SerialSessionSettings.MaxBaudRate)
        {
            HasBaudRateError = true;
            ErrorMessage = LangStrings.Get("Serial_ErrBaudRateRange");
            return;
        }

        var settings = new SerialSessionSettings
        {
            PortName = portName,
            BaudRate = baudRate,
            DataBits = DataBits,
            Parity = Parity,
            StopBits = StopBits,
            Handshake = Handshake,
            DtrEnable = DtrEnable,
            RtsEnable = IsRtsEditable && RtsEnable,
            TextEncoding = TextEncoding,
            FrameMode = FrameMode,
            FrameTimeoutMilliseconds = Math.Clamp(FrameTimeoutMilliseconds, 0, SerialSessionSettings.MaxFrameTimeoutMilliseconds),
            AutoReconnect = AutoReconnect,
        };
        if (!settings.TryValidate(out var errorKey))
        {
            ErrorMessage = LangStrings.Get(errorKey);
            return;
        }

        Result = new SerialSessionDialogResult(Name.Trim(), Group.Trim(), settings, _initialPresets);
        ConfirmRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>取消新建</summary>
    [RelayCommand]
    private void Cancel()
    {
        Result = null;
        CancelRequested?.Invoke(this, EventArgs.Empty);
    }

    partial void OnSelectedPortChanged(SerialPortInfo? value)
    {
        if (value is not null && !string.Equals(PortName, value.PortName, StringComparison.OrdinalIgnoreCase))
        {
            PortName = value.PortName;
        }
    }

    partial void OnHandshakeChanged(SerialHandshake value)
    {
        if (!IsRtsEditable)
        {
            RtsEnable = false;
        }
    }

    private void ClearErrors()
    {
        ErrorMessage = string.Empty;
        HasPortError = false;
        HasBaudRateError = false;
    }

    #endregion
}