using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Modbus;
using DevicePoller.Localization;

namespace DevicePoller.ViewModels;

/// <summary>PLC模拟器寄存器行（可编辑，写回 Modbus 从站模拟缓冲）</summary>
public sealed partial class SlaveRegisterRow : ViewModelBase
{
    #region 字段与构造

    private readonly ModbusSlaveSimulator _simulator;

    public SlaveRegisterRow(int address, ModbusSlaveSimulator simulator)
    {
        Address = address;
        _simulator = simulator;
        ValueText = _simulator.GetHoldingRegister((ushort)address).ToString();
    }

    #endregion

    #region 属性与命令

    /// <summary>寄存器地址（只读）</summary>
    public int Address { get; }

    /// <summary>值文本（可编辑；合法数字实时写回模拟器）</summary>
    [ObservableProperty]
    public partial string ValueText { get; set; }

    partial void OnValueTextChanged(string value)
    {
        if (ushort.TryParse(value, out var parsed))
        {
            _simulator.SetHoldingRegister((ushort)Address, parsed);
        }
    }

    /// <summary>从模拟器缓冲刷新显示（对方系统写入后同步）</summary>
    public void Refresh()
        => ValueText = _simulator.GetHoldingRegister((ushort)Address).ToString();

    #endregion
}

/// <summary>PLC模拟器：启动/停止 + 保持寄存器表编辑（模拟 Modbus 从站设备）</summary>
public sealed partial class PlcSimulatorViewModel : ViewModelBase, IDisposable
{
    #region 字段与构造

    private readonly ModbusSlaveSimulator _simulator = new();
    private readonly DispatcherTimer _refreshTimer;

    public PlcSimulatorViewModel()
    {
        _refreshTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(500), DispatcherPriority.Background, (s, e) => RefreshRows());
        for (var address = 0; address < 50; address++)
        {
            HoldingRegisters.Add(new SlaveRegisterRow(address, _simulator));
        }
    }

    #endregion

    #region 可观察属性

    /// <summary>保持寄存器表（地址 0-49）</summary>
    public ObservableCollection<SlaveRegisterRow> HoldingRegisters { get; } = [];

    [ObservableProperty]
    public partial string Port { get; set; } = "1502";

    [ObservableProperty]
    public partial bool IsRunning { get; set; }

    [ObservableProperty]
    public partial string StatusText { get; set; } = Strings.Get("Sim_NotStarted");

    #endregion

    #region 命令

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
            await Task.Run(() => _simulator.Start(portValue));
            IsRunning = true;
            StatusText = Strings.Format("Sim_Running", portValue);
            _refreshTimer.Start();
        }
        catch (Exception ex)
        {
            StatusText = Strings.Format("Sim_StartFailed", ex.Message);
        }
    }

    [RelayCommand]
    private async Task StopAsync()
    {
        await Task.Run(_simulator.Stop);
        _refreshTimer.Stop();
        IsRunning = false;
        StatusText = Strings.Get("Sim_NotStarted");
    }

    #endregion

    #region 私有方法

    // 运行中定时刷新：对方系统写入的值同步到表格
    private void RefreshRows()
    {
        foreach (var row in HoldingRegisters)
        {
            row.Refresh();
        }
    }

    #endregion

    #region 生命周期

    public void Dispose()
    {
        _refreshTimer.Stop();
        _simulator.Dispose();
    }

    #endregion
}
