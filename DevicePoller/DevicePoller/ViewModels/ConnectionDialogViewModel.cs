using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Modbus;
using DevicePoller.Localization;
using DevicePoller.Services;

namespace DevicePoller.ViewModels;

/// <summary>对话框结果：连接名与参数</summary>
public sealed record ConnectionDialogResult(string Name, ModbusConnectionSettings Settings);

/// <summary>
/// 新建连接对话框：传输默认 Modbus Tcp、地址默认 127.0.0.1、端口默认 502、超时默认 1s
/// 地址留空提交时自动使用默认值
/// </summary>
public sealed partial class ConnectionDialogViewModel : ViewModelBase
{
    /// <summary>确认后携带的结果（取消时为 null）</summary>
    public ConnectionDialogResult? Result { get; private set; }

    /// <summary>校验通过请求关闭（窗口层订阅并携带 Result 关闭）</summary>
    public event EventHandler? ConfirmRequested;

    /// <summary>取消请求关闭</summary>
    public event EventHandler? CancelRequested;

    public ConnectionDialogViewModel(string defaultName)
    {
        name = defaultName;
    }

    [ObservableProperty]
    private string name;

    /// <summary>传输类型显示名（下拉，默认 Modbus Tcp）</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Transport))]
    [NotifyPropertyChangedFor(nameof(IsTcp))]
    [NotifyPropertyChangedFor(nameof(IsRtu))]
    private string transportDisplay = ModbusTransportDisplay.Tcp;

    /// <summary>主机地址（留空提交时默认 127.0.0.1）</summary>
    [ObservableProperty]
    private string host = string.Empty;

    /// <summary>端口（默认 502）</summary>
    [ObservableProperty]
    private string port = "502";

    [ObservableProperty]
    private string portName = "COM1";

    [ObservableProperty]
    private string baudRate = "9600";

    [ObservableProperty]
    private SerialParity parity = SerialParity.None;

    [ObservableProperty]
    private SerialStopBits stopBits = SerialStopBits.One;

    /// <summary>超时（毫秒，默认 1000）</summary>
    [ObservableProperty]
    private string timeoutMilliseconds = "1000";

    [ObservableProperty]
    private string errorMessage = string.Empty;

    /// <summary>传输类型枚举（由显示名映射）</summary>
    public ModbusTransport Transport => ModbusTransportDisplay.ToTransport(TransportDisplay);

    /// <summary>TCP 参数区显隐</summary>
    public bool IsTcp => Transport == ModbusTransport.Tcp;

    /// <summary>RTU 参数区显隐</summary>
    public bool IsRtu => Transport == ModbusTransport.Rtu;

    /// <summary>ComboBox 选项：传输类型显示名</summary>
    public static string[] TransportDisplayOptions { get; } = ModbusTransportDisplay.All;

    /// <summary>ComboBox 选项：校验位</summary>
    public static SerialParity[] ParityOptions { get; } = [SerialParity.None, SerialParity.Even, SerialParity.Odd];

    /// <summary>ComboBox 选项：停止位</summary>
    public static SerialStopBits[] StopBitsOptions { get; } = [SerialStopBits.One, SerialStopBits.Two];

    [RelayCommand]
    private void Confirm()
    {
        ErrorMessage = string.Empty;

        if (string.IsNullOrWhiteSpace(Name))
        {
            ErrorMessage = Strings.Get("Dialog_NameRequired");
            return;
        }

        if (!int.TryParse(Port, out var portValue) || !int.TryParse(BaudRate, out var baudValue)
            || !int.TryParse(TimeoutMilliseconds, out var timeoutValue))
        {
            ErrorMessage = Strings.Get("Status_InvalidParams");
            return;
        }

        Result = new ConnectionDialogResult(
            Name.Trim(),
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
            });
        ConfirmRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void Cancel()
        => CancelRequested?.Invoke(this, EventArgs.Empty);
}
