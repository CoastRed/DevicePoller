using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using DevicePoller.Localization;
using DevicePoller.Services;
using DevicePoller.ViewModels;
using Xunit;

namespace DevicePoller.Core.Tests.ViewModels;

public sealed class PlcSimulatorInlineFormTests
{
    [Fact]
    public void AddPlc_TCP_多从站多区段生成完整配置()
    {
        var vm = CreateVm();
        vm.NewPlcName = "PLC-A";
        AddRow(vm, "1", 2, "0", "10");
        AddRow(vm, "1", 0, "5", "5");
        AddRow(vm, "2", 3, "100", "4");

        vm.AddPlcCommand.Execute(null);

        Assert.Equal(Strings.Get("Sim_PlcAdded"), vm.AddPlcStatusText);
        var plc = Assert.Single(vm.Plcs);
        Assert.Equal("PLC-A", plc.Name);
        var config = plc.ExportConfig();
        Assert.Equal(ModbusTransport.Tcp, config.Protocol);
        Assert.Equal("127.0.0.1", config.Host);
        Assert.Equal(502, config.Port);
        Assert.Equal(RegisterWordOrder.ABCD, config.WordOrder);
        Assert.Equal(2, config.Slaves.Count);
        Assert.Equal((byte)1, config.Slaves[0].UnitId);
        Assert.Equal(2, config.Slaves[0].Segments.Count);
        Assert.Equal(ModbusFunctionCode.ReadCoils, config.Slaves[0].Segments[1].FunctionCode);
        Assert.Equal((byte)2, config.Slaves[1].UnitId);
        Assert.Equal(ModbusFunctionCode.ReadInputRegisters, config.Slaves[1].Segments[0].FunctionCode);
        Assert.Empty(vm.NewPlcSegments);
    }

    [Fact]
    public void AddPlc_RTU_串口参数写入配置()
    {
        var vm = CreateVm();
        vm.NewPlcName = "PLC-RTU";
        vm.NewPlcProtocolDisplay = ModbusTransportDisplay.Rtu;
        vm.NewPlcPortName = "COM3";
        vm.NewPlcBaudRate = "19200";
        vm.NewPlcParity = SerialParity.Even;
        vm.NewPlcStopBits = SerialStopBits.Two;
        vm.NewPlcWordOrder = RegisterWordOrder.CDAB;

        vm.AddPlcCommand.Execute(null);

        var config = Assert.Single(vm.Plcs).ExportConfig();
        Assert.Equal(ModbusTransport.Rtu, config.Protocol);
        Assert.Equal("COM3", config.PortName);
        Assert.Equal(19200, config.BaudRate);
        Assert.Equal(SerialParity.Even, config.Parity);
        Assert.Equal(SerialStopBits.Two, config.StopBits);
        Assert.Equal(RegisterWordOrder.CDAB, config.WordOrder);
        Assert.Empty(config.Slaves);
    }

    [Fact]
    public void AddPlc_名称已存在时拒绝()
    {
        var vm = CreateVm();
        vm.NewPlcName = "PLC-A";
        vm.AddPlcCommand.Execute(null);

        vm.NewPlcName = "plc-a";
        vm.AddPlcCommand.Execute(null);

        Assert.Single(vm.Plcs);
        Assert.Equal(Strings.Get("Sim_PlcNameExists"), vm.AddPlcStatusText);
    }

    [Fact]
    public void AddPlc_TCP端口与已有虚拟PLC冲突时拒绝()
    {
        var vm = CreateVm();
        vm.NewPlcName = "PLC-A";
        vm.AddPlcCommand.Execute(null);

        vm.NewPlcName = "PLC-B";
        vm.AddPlcCommand.Execute(null);

        Assert.Single(vm.Plcs);
        Assert.Equal(Strings.Get("Sim_PortExists"), vm.AddPlcStatusText);
    }

    [Fact]
    public void AddPlc_同从站同类型区段重叠时拒绝()
    {
        var vm = CreateVm();
        vm.NewPlcName = "PLC-C";
        AddRow(vm, "1", 2, "0", "10");
        AddRow(vm, "1", 2, "5", "10");

        vm.AddPlcCommand.Execute(null);

        Assert.Empty(vm.Plcs);
        Assert.Equal(Strings.Get("Sim_SegmentOverlap"), vm.AddPlcStatusText);
    }

    [Fact]
    public void AddPlc_RTU缺串口名时拒绝()
    {
        var vm = CreateVm();
        vm.NewPlcName = "PLC-D";
        vm.NewPlcProtocolDisplay = ModbusTransportDisplay.Rtu;
        vm.NewPlcPortName = " ";

        vm.AddPlcCommand.Execute(null);

        Assert.Empty(vm.Plcs);
        Assert.Equal(Strings.Get("Sim_InvalidPortName"), vm.AddPlcStatusText);
    }

    [Fact]
    public void AddPlc_标签解析去重()
    {
        var vm = CreateVm();
        vm.NewPlcName = "PLC-E";
        vm.NewPlcTags = "台架, 产线A ,台架";

        vm.AddPlcCommand.Execute(null);

        Assert.Equal(["台架", "产线A"], Assert.Single(vm.Plcs).ExportConfig().Tags);
    }

    [Fact]
    public void 协议切换_动态显隐TCP与RTU参数区()
    {
        var vm = CreateVm();
        Assert.True(vm.NewPlcIsTcp);
        Assert.False(vm.NewPlcIsRtu);

        vm.NewPlcProtocolDisplay = ModbusTransportDisplay.Rtu;

        Assert.False(vm.NewPlcIsTcp);
        Assert.True(vm.NewPlcIsRtu);
    }

    private static PlcSimulatorViewModel CreateVm()
        => new(new NullDialogService(), new PollerProject());

    private static void AddRow(PlcSimulatorViewModel vm, string slaveId, int areaIndex, string start, string count)
    {
        vm.AddDraftSegmentCommand.Execute(null);
        var row = vm.NewPlcSegments[^1];
        row.SlaveIdText = slaveId;
        row.AreaIndex = areaIndex;
        row.StartText = start;
        row.CountText = count;
    }

    private sealed class NullDialogService : IDialogService
    {
        public Task<ConnectionDialogResult?> ShowConnectionDialogAsync(ConnectionDialogViewModel viewModel)
            => Task.FromResult<ConnectionDialogResult?>(null);

        public Task<bool> ShowConfirmAsync(string title, string message)
            => Task.FromResult(false);
    }
}
