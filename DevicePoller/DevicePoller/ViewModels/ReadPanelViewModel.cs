using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Modbus;
using DevicePoller.Localization;

namespace DevicePoller.ViewModels;

/// <summary>读取操作面板：四区读取与结果展示</summary>
public sealed partial class ReadPanelViewModel : ViewModelBase, IDisposable
{
    private readonly Func<IProtocolClient?> clientProvider;
    private readonly SemaphoreSlim gate;

    public ReadPanelViewModel(Func<IProtocolClient?> clientProvider, SemaphoreSlim gate)
    {
        this.clientProvider = clientProvider;
        this.gate = gate;
    }

    /// <summary>读取结果行</summary>
    public ObservableCollection<RegisterRow> Results { get; } = [];

    /// <summary>ComboBox 选项：读取功能码</summary>
    public static ModbusFunctionCode[] ReadOptions { get; } =
    [
        ModbusFunctionCode.ReadCoils,
        ModbusFunctionCode.ReadDiscreteInputs,
        ModbusFunctionCode.ReadHoldingRegisters,
        ModbusFunctionCode.ReadInputRegisters,
    ];

    [ObservableProperty]
    private ModbusFunctionCode functionCode = ModbusFunctionCode.ReadHoldingRegisters;

    [ObservableProperty]
    private string slaveId = "1";

    [ObservableProperty]
    private string startAddress = "0";

    [ObservableProperty]
    private string count = "10";

    [ObservableProperty]
    private string statusText = Strings.Get("Status_Ready");

    /// <summary>从站号（轮询复用）</summary>
    public byte ResolveSlaveId()
        => byte.TryParse(SlaveId, out var slaveId) ? slaveId : (byte)1;

    [RelayCommand]
    private async Task ReadAsync()
    {
        if (!RegisterPanelParse.TryParseCommon(SlaveId, StartAddress, Count, out var slaveIdValue, out var start, out var count))
        {
            StatusText = Strings.Get("Status_ParseInvalid");
            return;
        }

        await gate.WaitAsync();
        try
        {
            StatusText = Strings.Get("Status_ReadRunning");
            var rows = await Task.Run(() =>
            {
                var client = ClientOrThrow();
                return FunctionCode switch
                {
                    ModbusFunctionCode.ReadCoils => RegisterPanelParse.ToRows(start, client.ReadCoils(slaveIdValue, start, count)),
                    ModbusFunctionCode.ReadDiscreteInputs => RegisterPanelParse.ToRows(start, client.ReadDiscreteInputs(slaveIdValue, start, count)),
                    ModbusFunctionCode.ReadInputRegisters => RegisterPanelParse.ToRows(start, client.ReadInputRegisters(slaveIdValue, start, count)),
                    _ => RegisterPanelParse.ToRows(start, client.ReadHoldingRegisters(slaveIdValue, start, count)),
                };
            });

            Results.Clear();
            foreach (var row in rows)
            {
                Results.Add(row);
            }

            StatusText = Strings.Format("Status_ReadSuccess", rows.Length);
        }
        catch (Exception ex)
        {
            StatusText = Strings.Format("Status_ReadFailed", ex.Message);
        }
        finally
        {
            gate.Release();
        }
    }

    private IProtocolClient ClientOrThrow()
        => clientProvider() ?? throw new InvalidOperationException(Strings.Get("Error_NotConnected"));

    public void Dispose()
    {
        gate.Dispose();
    }
}
