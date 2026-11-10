using System.Collections.ObjectModel;
using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Modbus;
using DevicePoller.Localization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace DevicePoller.ViewModels;

/// <summary>结果表格行</summary>
public sealed record RegisterRow(int Address, string Value, string Hex);

/// <summary>手动读写面板：四区读写与结果展示</summary>
public sealed partial class ReadWritePanelViewModel : ViewModelBase, IDisposable
{
    private readonly Func<IProtocolClient?> clientProvider;
    private readonly SemaphoreSlim gate = new(1, 1);

    public ReadWritePanelViewModel(Func<IProtocolClient?> clientProvider)
    {
        this.clientProvider = clientProvider;
    }

    /// <summary>读写结果行</summary>
    public ObservableCollection<RegisterRow> Results { get; } = [];

    /// <summary>ComboBox 选项：功能码</summary>
    public static ModbusFunctionCode[] FunctionCodeOptions { get; } =
    [
        ModbusFunctionCode.ReadCoils,
        ModbusFunctionCode.ReadDiscreteInputs,
        ModbusFunctionCode.ReadHoldingRegisters,
        ModbusFunctionCode.ReadInputRegisters,
        ModbusFunctionCode.WriteCoils,
        ModbusFunctionCode.WriteHoldingRegisters,
    ];

    [ObservableProperty]
    private ModbusFunctionCode functionCode = ModbusFunctionCode.ReadHoldingRegisters;

    [ObservableProperty]
    private string slaveId = "1";

    [ObservableProperty]
    private string startAddress = "0";

    [ObservableProperty]
    private string count = "10";

    /// <summary>写值（逗号分隔；单值即单写）</summary>
    [ObservableProperty]
    private string writeValues = "1, 2, 3";

    [ObservableProperty]
    private string statusText = Strings.Get("Status_Ready");

    /// <summary>当前功能码是否支持写入</summary>
    public bool IsWriteTarget => FunctionCode is ModbusFunctionCode.WriteCoils or ModbusFunctionCode.WriteHoldingRegisters;

    /// <summary>读取命令</summary>
    [RelayCommand]
    private async Task ReadAsync()
    {
        if (!TryParseCommon(out var slaveIdValue, out var start, out var count))
        {
            return;
        }

        await gate.WaitAsync();
        try
        {
            StatusText = Strings.Get("Status_ReadRunning");
            var rows = await Task.Run(() => ExecuteRead(slaveIdValue, start, count));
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

    /// <summary>写入命令</summary>
    [RelayCommand]
    private async Task WriteAsync()
    {
        if (!TryParseCommon(out var slaveIdValue, out var start, out _))
        {
            return;
        }

        if (!TryParseValues(WriteValues, out var values))
        {
            StatusText = Strings.Get("Status_WriteValuesInvalid");
            return;
        }

        await gate.WaitAsync();
        try
        {
            StatusText = Strings.Get("Status_WriteRunning");
            await Task.Run(() => ExecuteWrite(slaveIdValue, start, values));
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

    partial void OnFunctionCodeChanged(ModbusFunctionCode value)
        => OnPropertyChanged(nameof(IsWriteTarget));

    private IProtocolClient ClientOrThrow()
        => clientProvider() ?? throw new InvalidOperationException(Strings.Get("Error_NotConnected"));

    private RegisterRow[] ExecuteRead(byte slaveIdValue, ushort start, ushort count)
    {
        var client = ClientOrThrow();
        return FunctionCode switch
        {
            ModbusFunctionCode.ReadCoils or ModbusFunctionCode.WriteCoils
                => ToRows(start, client.ReadCoils(slaveIdValue, start, count)),
            ModbusFunctionCode.ReadDiscreteInputs
                => ToRows(start, client.ReadDiscreteInputs(slaveIdValue, start, count)),
            _ => ToRows(start, client.ReadHoldingRegisters(slaveIdValue, start, count)),
        };
    }

    private void ExecuteWrite(byte slaveIdValue, ushort start, ushort[] values)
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
    }

    private bool TryParseCommon(out byte slaveIdValue, out ushort start, out ushort count)
    {
        slaveIdValue = 0;
        start = 0;
        count = 0;
        if (!byte.TryParse(SlaveId, out slaveIdValue)
            || !ushort.TryParse(StartAddress, out start)
            || !ushort.TryParse(Count, out count))
        {
            StatusText = Strings.Get("Status_ParseInvalid");
            return false;
        }

        return true;
    }

    private static bool TryParseValues(string text, out ushort[] values)
    {
        values = [];
        var parts = text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            return false;
        }

        values = new ushort[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!ushort.TryParse(parts[i], out values[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static RegisterRow[] ToRows(ushort start, ReadOnlySpan<bool> values)
    {
        var rows = new RegisterRow[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            rows[i] = new RegisterRow(start + i, values[i] ? "True" : "False", string.Empty);
        }

        return rows;
    }

    private static RegisterRow[] ToRows(ushort start, ReadOnlySpan<ushort> values)
    {
        var rows = new RegisterRow[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            rows[i] = new RegisterRow(start + i, values[i].ToString(), "0x" + values[i].ToString("X4"));
        }

        return rows;
    }

    public void Dispose()
    {
        gate.Dispose();
    }
}





