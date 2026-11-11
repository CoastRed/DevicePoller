using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Modbus;
using DevicePoller.Core.Polling;
using Avalonia.Media;
using DevicePoller.Localization;

namespace DevicePoller.ViewModels;

/// <summary>单个连接会话：参数编辑、连接控制、手动读写、轮询监视</summary>
public sealed partial class ConnectionViewModel : ViewModelBase, IDisposable
{
    private readonly IProtocolClientFactory factory;
    private readonly SemaphoreSlim gate = new(1, 1);
    private IProtocolClient? client;
    private PollingJob? pollingJob;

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
        Read = new ReadPanelViewModel(() => client, gate);
        Write = new WritePanelViewModel(() => client, gate);
    }


    /// <summary>列表选中态（控制高亮）</summary>
    [ObservableProperty]
    private bool isSelected;

    [ObservableProperty]
    private string name;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTcp))]
    [NotifyPropertyChangedFor(nameof(IsRtu))]
    [NotifyPropertyChangedFor(nameof(TransportDisplay))]
    private ModbusTransport transport;

    /// <summary>传输类型显示名</summary>
    public string TransportDisplay => ModbusTransportDisplay.From(Transport);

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
    [NotifyPropertyChangedFor(nameof(StatusBrush))]
    private bool isConnected;

    /// <summary>状态颜色（绿=已连接，灰=未连接）</summary>
    public IBrush StatusBrush
        => IsConnected ? Brushes.Green : Brushes.Gray;

    [ObservableProperty]
    private string statusText = Strings.Get("Status_NotConnected");

    /// <summary>读取面板</summary>
    public ReadPanelViewModel Read { get; }

    /// <summary>写入面板</summary>
    public WritePanelViewModel Write { get; }

    /// <summary>轮询监视：线圈区</summary>
    public ObservableCollection<RegisterRow> MonitorCoils { get; } = [];

    /// <summary>轮询监视：离散输入区</summary>
    public ObservableCollection<RegisterRow> MonitorDiscrete { get; } = [];

    /// <summary>轮询监视：保持寄存器区</summary>
    public ObservableCollection<RegisterRow> MonitorHolding { get; } = [];

    /// <summary>轮询监视：输入寄存器区</summary>
    public ObservableCollection<RegisterRow> MonitorInput { get; } = [];

    [ObservableProperty]
    private ModbusFunctionCode pollingFunctionCode = ModbusFunctionCode.ReadHoldingRegisters;

    [ObservableProperty]
    private string pollingStartAddress = "0";

    [ObservableProperty]
    private string pollingCount = "10";

    [ObservableProperty]
    private string pollingInterval = "500";

    [ObservableProperty]
    private bool isPolling;

    [ObservableProperty]
    private string pollStatusText = "未启动";

    /// <summary>ComboBox 选项：传输类型</summary>
    public static ModbusTransport[] TransportOptions { get; } = [ModbusTransport.Tcp, ModbusTransport.Rtu];

    /// <summary>ComboBox 选项：校验位</summary>
    public static SerialParity[] ParityOptions { get; } = [SerialParity.None, SerialParity.Even, SerialParity.Odd];

    /// <summary>ComboBox 选项：停止位</summary>
    public static SerialStopBits[] StopBitsOptions { get; } = [SerialStopBits.One, SerialStopBits.Two];

    /// <summary>ComboBox 选项：轮询功能码（仅四个读功能码）</summary>
    public static ModbusFunctionCode[] PollingOptions { get; } =
    [
        ModbusFunctionCode.ReadCoils,
        ModbusFunctionCode.ReadDiscreteInputs,
        ModbusFunctionCode.ReadHoldingRegisters,
        ModbusFunctionCode.ReadInputRegisters,
    ];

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
            StatusText = Strings.Get("Status_Connecting");
            await Task.Run(() =>
            {
                DisconnectCore();
                client = factory.Create(settings);
                client.Connect();
            });
            IsConnected = true;
            StatusText = Strings.Format("Status_Connected", settings.Transport);
        }
        catch (Exception ex)
        {
            IsConnected = false;
            StatusText = Strings.Format("Status_ConnectFailed", ex.Message);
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
            StopPollingCore();
            await Task.Run(DisconnectCore);
            IsConnected = false;
            StatusText = Strings.Get("Status_NotConnected");
        }
        finally
        {
            gate.Release();
        }
    }

    [RelayCommand]
    private void StartPolling()
    {
        if (!IsConnected)
        {
            PollStatusText = Strings.Get("Poll_NeedConnection");
            return;
        }

        if (client is null || !int.TryParse(PollingStartAddress, out var start)
            || !int.TryParse(PollingCount, out var count) || !int.TryParse(PollingInterval, out var interval))
        {
            PollStatusText = Strings.Get("Poll_InvalidParams");
            return;
        }

        var config = new PollingConfig
        {
            FunctionCode = PollingFunctionCode,
            StartAddress = (ushort)start,
            Count = (ushort)count,
            IntervalMs = interval,
        };
        pollingJob = new PollingJob(client, config, ResolveSlaveId(), HandlePollingSnapshot);
        pollingJob.Start();
        IsPolling = true;
        PollStatusText = Strings.Get("Poll_Started");
    }

    [RelayCommand]
    private void StopPolling()
    {
        StopPollingCore();
        PollStatusText = Strings.Get("Poll_Stopped");
    }

    private void StopPollingCore()
    {
        pollingJob?.Stop();
        pollingJob?.Dispose();
        pollingJob = null;
        IsPolling = false;
    }

    // 轮询回调在后台线程触发，集合更新调度回 UI 线程
    private void HandlePollingSnapshot(PollingSnapshot snapshot)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (snapshot.Error is not null)
            {
                PollStatusText = Strings.Format("Poll_Error", snapshot.Error);
                return;
            }

            ObservableCollection<RegisterRow> target = PollingFunctionCode switch
            {
                ModbusFunctionCode.ReadCoils => MonitorCoils,
                ModbusFunctionCode.ReadDiscreteInputs => MonitorDiscrete,
                ModbusFunctionCode.ReadInputRegisters => MonitorInput,
                _ => MonitorHolding,
            };

            target.Clear();
            for (var i = 0; i < snapshot.Registers.Length; i++)
            {
                target.Add(new RegisterRow(snapshot.StartAddress + i, snapshot.Registers[i].ToString(), "0x" + snapshot.Registers[i].ToString("X4")));
            }

            for (var i = 0; i < snapshot.Coils.Length; i++)
            {
                target.Add(new RegisterRow(snapshot.StartAddress + i, snapshot.Coils[i] ? "True" : "False", string.Empty));
            }

            PollStatusText = Strings.Format("Status_Refreshed", snapshot.Timestamp.ToString("HH:mm:ss.fff"), snapshot.ElapsedMilliseconds);
        });
    }

    private byte ResolveSlaveId()
        => Read.ResolveSlaveId();

    private void DisconnectCore()
    {
        client?.Disconnect();
        client?.Dispose();
        client = null;
    }

    internal bool TryBuildSettings(out ModbusConnectionSettings settings)
    {
        if (!int.TryParse(Port, out var portValue) || !int.TryParse(BaudRate, out var baudValue)
            || !int.TryParse(TimeoutMilliseconds, out var timeoutValue))
        {
            StatusText = Strings.Get("Status_InvalidParams");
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

        /// <summary>按当前 UI 参数构建连接设置（供工程导出）</summary>
    public ModbusConnectionSettings BuildSettings()
        => TryBuildSettings(out var settings) ? settings : new ModbusConnectionSettings();

    /// <summary>导出轮询配置（null 表示 UI 未启用轮询）</summary>
    public PollingConfig? ExportPollingConfig()
    {
        if (!IsPolling && !int.TryParse(PollingStartAddress, out _))
        {
            return null;
        }

        if (!int.TryParse(PollingStartAddress, out var start) || !int.TryParse(PollingCount, out var count)
            || !int.TryParse(PollingInterval, out var interval))
        {
            return null;
        }

        return new PollingConfig
        {
            FunctionCode = PollingFunctionCode,
            StartAddress = (ushort)start,
            Count = (ushort)count,
            IntervalMs = interval,
        };
    }

    /// <summary>从工程配置恢复轮询参数（不自动启动）</summary>
    public void ApplyPollingConfig(PollingConfig config)
    {
        PollingFunctionCode = config.FunctionCode;
        PollingStartAddress = config.StartAddress.ToString();
        PollingCount = config.Count.ToString();
        PollingInterval = config.IntervalMs.ToString();
    }

    public void Dispose()
    {
        StopPollingCore();
        DisconnectCore();
        Read.Dispose();
        Write.Dispose();
        gate.Dispose();
    }
}







