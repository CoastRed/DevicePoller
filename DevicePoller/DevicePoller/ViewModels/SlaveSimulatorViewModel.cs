using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Modbus;
using DevicePoller.Localization;

namespace DevicePoller.ViewModels;

/// <summary>从站模拟器寄存器行（可编辑，写回模拟器缓冲）</summary>
public sealed partial class SlaveRegisterRow : ViewModelBase
{
    private readonly ModbusSlaveSimulator simulator;

    public SlaveRegisterRow(int address, ModbusSlaveSimulator simulator)
    {
        Address = address;
        this.simulator = simulator;
        valueText = simulator.GetHoldingRegister((ushort)address).ToString();
    }

    /// <summary>寄存器地址（只读）</summary>
    public int Address { get; }

    /// <summary>值文本（可编辑；合法数字实时写回模拟器）</summary>
    [ObservableProperty]
    private string valueText;

    partial void OnValueTextChanged(string value)
    {
        if (ushort.TryParse(value, out var parsed))
        {
            simulator.SetHoldingRegister((ushort)Address, parsed);
        }
    }

    /// <summary>从模拟器缓冲刷新显示（对方系统写入后同步）</summary>
    public void Refresh()
        => ValueText = simulator.GetHoldingRegister((ushort)Address).ToString();
}

/// <summary>从站模拟器：启动/停止 + 保持寄存器表编辑</summary>
public sealed partial class SlaveSimulatorViewModel : ViewModelBase, IDisposable
{
    private readonly ModbusSlaveSimulator simulator = new();
    private readonly DispatcherTimer refreshTimer;

    public SlaveSimulatorViewModel()
    {
        refreshTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(500), DispatcherPriority.Background, (s, e) => RefreshRows());
        for (var address = 0; address < 50; address++)
        {
            HoldingRegisters.Add(new SlaveRegisterRow(address, simulator));
        }
    }

    /// <summary>保持寄存器表（地址 0-49）</summary>
    public ObservableCollection<SlaveRegisterRow> HoldingRegisters { get; } = [];

    [ObservableProperty]
    private string port = "1502";

    [ObservableProperty]
    private bool isRunning;

    [ObservableProperty]
    private string statusText = Strings.Get("Sim_NotStarted");

    [RelayCommand]
    private async Task StartAsync()
    {
        if (!int.TryParse(Port, out var portValue) || portValue is < 1 or > 65535)
        {
            StatusText = Strings.Get("Sim_InvalidPort");
            return;
        }

        try
        {
            await Task.Run(() => simulator.Start(portValue));
            IsRunning = true;
            StatusText = Strings.Format("Sim_Running", portValue);
            refreshTimer.Start();
        }
        catch (Exception ex)
        {
            StatusText = Strings.Format("Sim_StartFailed", ex.Message);
        }
    }

    [RelayCommand]
    private async Task StopAsync()
    {
        await Task.Run(simulator.Stop);
        refreshTimer.Stop();
        IsRunning = false;
        StatusText = Strings.Get("Sim_NotStarted");
    }

    // 运行中定时刷新：对方系统写入的值同步到表格
    private void RefreshRows()
    {
        foreach (var row in HoldingRegisters)
        {
            row.Refresh();
        }
    }

    public void Dispose()
    {
        refreshTimer.Stop();
        simulator.Dispose();
    }
}

