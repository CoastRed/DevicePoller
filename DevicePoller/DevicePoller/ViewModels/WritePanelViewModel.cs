using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Modbus;
using DevicePoller.Localization;

namespace DevicePoller.ViewModels;

/// <summary>写入操作面板：线圈与保持寄存器写入</summary>
public sealed partial class WritePanelViewModel : ViewModelBase, IDisposable
{
    private readonly Func<IProtocolClient?> clientProvider;
    private readonly SemaphoreSlim gate;

    public WritePanelViewModel(Func<IProtocolClient?> clientProvider, SemaphoreSlim gate)
    {
        this.clientProvider = clientProvider;
        this.gate = gate;
    }

    /// <summary>ComboBox 选项：写入功能码</summary>
    public static ModbusFunctionCode[] WriteOptions { get; } =
    [
        ModbusFunctionCode.WriteCoils,
        ModbusFunctionCode.WriteHoldingRegisters,
    ];

    [ObservableProperty]
    private ModbusFunctionCode functionCode = ModbusFunctionCode.WriteHoldingRegisters;

    [ObservableProperty]
    private string slaveId = "1";

    [ObservableProperty]
    private string startAddress = "0";

    /// <summary>写值（逗号分隔；单值即单写）</summary>
    [ObservableProperty]
    private string writeValues = "1, 2, 3";

    [ObservableProperty]
    private string statusText = Strings.Get("Status_Ready");

    [RelayCommand]
    private async Task WriteAsync()
    {
        if (!RegisterPanelParse.TryParseCommon(SlaveId, StartAddress, "1", out var slaveIdValue, out var start, out _))
        {
            StatusText = Strings.Get("Status_ParseInvalid");
            return;
        }

        if (!RegisterPanelParse.TryParseValues(WriteValues, out var values))
        {
            StatusText = Strings.Get("Status_WriteValuesInvalid");
            return;
        }

        await gate.WaitAsync();
        try
        {
            StatusText = Strings.Get("Status_WriteRunning");
            await Task.Run(() =>
            {
                var client = ClientOrThrow();
                if (FunctionCode == ModbusFunctionCode.WriteCoils)
                {
                    var coilValues = values.Select(v => v != 0).ToArray();
                    if (coilValues.Length == 1)
                    {
                        client.WriteSingleCoil(slaveIdValue, start, coilValues[0]);
                    }
                    else
                    {
                        client.WriteMultipleCoils(slaveIdValue, start, coilValues);
                    }

                    return;
                }

                if (values.Length == 1)
                {
                    client.WriteSingleRegister(slaveIdValue, start, values[0]);
                }
                else
                {
                    client.WriteMultipleRegisters(slaveIdValue, start, values);
                }
            });

            StatusText = Strings.Format("Status_WriteSuccess", values.Length);
        }
        catch (Exception ex)
        {
            StatusText = Strings.Format("Status_WriteFailed", ex.Message);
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
