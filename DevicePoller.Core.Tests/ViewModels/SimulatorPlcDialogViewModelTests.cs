using DevicePoller.Core.Configuration;
using DevicePoller.Localization;
using DevicePoller.Core.Modbus;
using DevicePoller.ViewModels;
using Xunit;

namespace DevicePoller.Core.Tests.ViewModels;

public sealed class SimulatorPlcDialogViewModelTests
{
    [Fact]
    public void Confirm_TCP_多从站多区段生成完整配置()
    {
        var vm = new SimulatorPlcDialogViewModel([], [], []);
        vm.Name = "PLC-A";
        AddRow(vm, "1", 2, "0", "10");
        AddRow(vm, "1", 0, "5", "5");
        AddRow(vm, "2", 3, "100", "4");

        vm.ConfirmCommand.Execute(null);

        var result = vm.Result;
        Assert.NotNull(result);
        Assert.Equal("PLC-A", result.Name);
        Assert.Equal(ModbusTransport.Tcp, result.Protocol);
        Assert.Equal("127.0.0.1", result.Host);
        Assert.Equal(502, result.Port);
        Assert.Equal(RegisterWordOrder.ABCD, result.WordOrder);
        Assert.Equal(2, result.Slaves.Count);
        Assert.Equal((byte)1, result.Slaves[0].UnitId);
        Assert.Equal(2, result.Slaves[0].Segments.Count);
        Assert.Equal(ModbusFunctionCode.ReadCoils, result.Slaves[0].Segments[1].FunctionCode);
        Assert.Equal((byte)2, result.Slaves[1].UnitId);
        Assert.Equal(ModbusFunctionCode.ReadInputRegisters, result.Slaves[1].Segments[0].FunctionCode);
    }

    [Fact]
    public void Confirm_RTU_串口参数写入配置()
    {
        var vm = new SimulatorPlcDialogViewModel([], [], []);
        vm.Name = "PLC-RTU";
        vm.ProtocolDisplay = ModbusTransportDisplay.Rtu;
        vm.PortName = "COM3";
        vm.BaudRate = "19200";
        vm.Parity = SerialParity.Even;
        vm.StopBits = SerialStopBits.Two;
        vm.WordOrder = RegisterWordOrder.CDAB;

        vm.ConfirmCommand.Execute(null);

        var result = vm.Result;
        Assert.NotNull(result);
        Assert.Equal(ModbusTransport.Rtu, result.Protocol);
        Assert.Equal("COM3", result.PortName);
        Assert.Equal(19200, result.BaudRate);
        Assert.Equal(SerialParity.Even, result.Parity);
        Assert.Equal(SerialStopBits.Two, result.StopBits);
        Assert.Equal(RegisterWordOrder.CDAB, result.WordOrder);
        Assert.Empty(result.Slaves);
    }

    [Fact]
    public void Confirm_名称已存在时拒绝()
    {
        var vm = new SimulatorPlcDialogViewModel(["PLC-A"], [], []);
        vm.Name = "plc-a";

        vm.ConfirmCommand.Execute(null);

        Assert.Null(vm.Result);
        Assert.Equal(Strings.Get("Sim_PlcNameExists"), vm.ErrorMessage);
    }

    [Fact]
    public void Confirm_TCP端口与已有虚拟PLC冲突时拒绝()
    {
        var vm = new SimulatorPlcDialogViewModel([], [502], []);
        vm.Name = "PLC-B";

        vm.ConfirmCommand.Execute(null);

        Assert.Null(vm.Result);
        Assert.Equal(Strings.Get("Sim_PortExists"), vm.ErrorMessage);
    }

    [Fact]
    public void Confirm_同从站同类型区段重叠时拒绝()
    {
        var vm = new SimulatorPlcDialogViewModel([], [], []);
        vm.Name = "PLC-C";
        AddRow(vm, "1", 2, "0", "10");
        AddRow(vm, "1", 2, "5", "10");

        vm.ConfirmCommand.Execute(null);

        Assert.Null(vm.Result);
        Assert.Equal(Strings.Get("Sim_SegmentOverlap"), vm.ErrorMessage);
    }

    [Fact]
    public void Confirm_RTU缺串口名时拒绝()
    {
        var vm = new SimulatorPlcDialogViewModel([], [], []);
        vm.Name = "PLC-D";
        vm.ProtocolDisplay = ModbusTransportDisplay.Rtu;
        vm.PortName = " ";

        vm.ConfirmCommand.Execute(null);

        Assert.Null(vm.Result);
        Assert.Equal(Strings.Get("Sim_InvalidPortName"), vm.ErrorMessage);
    }

    [Fact]
    public void Confirm_标签解析去重()
    {
        var vm = new SimulatorPlcDialogViewModel([], [], ["台架"]);
        vm.Name = "PLC-E";
        vm.TagsText = "台架, 产线A ,台架";

        vm.ConfirmCommand.Execute(null);

        Assert.Equal(["台架", "产线A"], vm.Result?.Tags);
    }

    private static void AddRow(SimulatorPlcDialogViewModel vm, string slaveId, int areaIndex, string start, string count)
    {
        vm.AddSegmentCommand.Execute(null);
        var row = vm.Segments[^1];
        row.SlaveIdText = slaveId;
        row.AreaIndex = areaIndex;
        row.StartText = start;
        row.CountText = count;
    }
}
