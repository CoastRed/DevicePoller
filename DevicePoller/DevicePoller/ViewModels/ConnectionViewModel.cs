using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Modbus;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace DevicePoller.ViewModels;

/// <summary>单个连接会话：参数编辑、连接控制、手动读写</summary>
public sealed partial class ConnectionViewModel : ViewModelBase, IDisposable
{
    private readonly IProtocolClientFactory factory;
    private readonly SemaphoreSlim gate = new(1, 1);
    private IProtocolClient? client;

    public ConnectionViewModel(IProtocolClientFactory factory, string connectionName, ModbusConnectionSettings settings)
    {
        this.factory = factory;
        name = connectionName;
        transport = settings.Transport;
        host = settings.Host;
        port = settings.Port.ToString();
        portName = settings.PortName;
        baudRate = settings.BaudRate.ToString();
        parity = settings.Parity;
        stopBits = settings.StopBits;
        timeoutMilliseconds = settings.TimeoutMilliseconds.ToString();
        ReadWrite = new ReadWritePanelViewModel(() => client);
    }

    /// <summary>读写面板</summary>
    public ReadWritePanelViewModel ReadWrite { get; }

    /// <summary>列表选中态（控制高亮）</summary>
    [ObservableProperty]
    private bool isSelected;

    [ObservableProperty]
    private string name;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTcp))]
    [NotifyPropertyChangedFor(nameof(IsRtu))]
    private ModbusTransport transport;

    [ObservableProperty]
    private string host;

    [ObservableProperty]
    private string port;

    [ObservableProperty]
    private string portName;

    [ObservableProperty]
    private string baudRate;

    [ObservableProperty]
    private SerialParity parity;

    [ObservableProperty]
    private SerialStopBits stopBits;

    [ObservableProperty]
    private string timeoutMilliseconds;

    [ObservableProperty]
    private bool isConnected;

    [ObservableProperty]
    private string statusText = "未连接";

    /// <summary>ComboBox 选项：传输类型</summary>
    public static ModbusTransport[] TransportOptions { get; } = [ModbusTransport.Tcp, ModbusTransport.Rtu];

    /// <summary>ComboBox 选项：校验位</summary>
    public static SerialParity[] ParityOptions { get; } = [SerialParity.None, SerialParity.Even, SerialParity.Odd];

    /// <summary>ComboBox 选项：停止位</summary>
    public static SerialStopBits[] StopBitsOptions { get; } = [SerialStopBits.One, SerialStopBits.Two];

    /// <summary>TCP 参数区显隐</summary>
    public bool IsTcp => Transport == ModbusTransport.Tcp;

    /// <summary>RTU 参数区显隐</summary>
    public bool IsRtu => Transport == ModbusTransport.Rtu;

    [RelayCommand]
    private async Task ConnectAsync()
    {
        if (!TryBuildSettings(out var settings))
        {
            return;
        }

        await gate.WaitAsync();
        try
        {
            StatusText = "连接中…";
            await Task.Run(() =>
            {
                DisconnectCore();
                client = factory.Create(settings);
                client.Connect();
            });
            IsConnected = true;
            StatusText = $"已连接（{settings.Transport}）";
        }
        catch (Exception ex)
        {
            IsConnected = false;
            StatusText = "连接失败：" + ex.Message;
        }
        finally
        {
            gate.Release();
        }
    }

    [RelayCommand]
    private async Task DisconnectAsync()
    {
        await gate.WaitAsync();
        try
        {
            await Task.Run(DisconnectCore);
            IsConnected = false;
            StatusText = "未连接";
        }
        finally
        {
            gate.Release();
        }
    }

    private void DisconnectCore()
    {
        client?.Disconnect();
        client?.Dispose();
        client = null;
    }

    private bool TryBuildSettings(out ModbusConnectionSettings settings)
    {
        if (!int.TryParse(Port, out var portValue) || !int.TryParse(BaudRate, out var baudValue)
            || !int.TryParse(TimeoutMilliseconds, out var timeoutValue))
        {
            StatusText = "参数无效：端口 / 波特率 / 超时必须为数字";
            settings = null!;
            return false;
        }

        settings = new ModbusConnectionSettings
        {
            Transport = Transport,
            Host = Host,
            Port = portValue,
            PortName = PortName,
            BaudRate = baudValue,
            Parity = Parity,
            StopBits = StopBits,
            TimeoutMilliseconds = timeoutValue,
        };
        return true;
    }


    public void Dispose()
    {
        DisconnectCore();
        ReadWrite.Dispose();
        gate.Dispose();
    }
}





