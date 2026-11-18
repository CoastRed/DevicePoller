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
    public void AddPlc_TCP_创建卡片且无预置从站()
    {
        var vm = CreateVm();
        vm.NewPlcName = "PLC-A";

        vm.AddPlcCommand.Execute(null);

        Assert.Equal(Strings.Get("Sim_PlcAdded"), vm.AddPlcStatusText);
        var plc = Assert.Single(vm.Plcs);
        Assert.Equal("PLC-A", plc.Name);
        var config = plc.ExportConfig();
        Assert.Equal(ModbusTransport.Tcp, config.Protocol);
        Assert.Equal("127.0.0.1", config.Host);
        Assert.Equal(502, config.Port);
        Assert.Equal(RegisterWordOrder.ABCD, config.WordOrder);
        Assert.Empty(config.Slaves);
        Assert.Same(plc, vm.SegmentTargetPlc);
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

    [Fact]
    public void AddSegmentToPlc_挂到选中PLC并自动建从站()
    {
        var vm = CreateVm();
        vm.NewPlcName = "PLC-A";
        vm.AddPlcCommand.Execute(null);
        vm.SegmentSlaveIdText = "1";
        vm.SegmentAreaIndex = 2;
        vm.SegmentStartText = "0";
        vm.SegmentCountText = "10";

        vm.AddSegmentToPlcCommand.Execute(null);

        Assert.Null(vm.SegmentStatusText);
        var config = Assert.Single(vm.Plcs).ExportConfig();
        var slave = Assert.Single(config.Slaves);
        Assert.Equal((byte)1, slave.UnitId);
        var segment = Assert.Single(slave.Segments);
        Assert.Equal(ModbusFunctionCode.ReadHoldingRegisters, segment.FunctionCode);
        Assert.Equal((ushort)0, segment.Start);
        Assert.Equal((ushort)10, segment.Count);
    }

    [Fact]
    public void AddSegmentToPlc_完全相同区段重复添加时拒绝()
    {
        var vm = CreateVm();
        vm.NewPlcName = "PLC-A";
        vm.AddPlcCommand.Execute(null);
        vm.SegmentSlaveIdText = "1";
        vm.SegmentAreaIndex = 2;
        vm.SegmentStartText = "0";
        vm.SegmentCountText = "10";
        vm.AddSegmentToPlcCommand.Execute(null);

        vm.AddSegmentToPlcCommand.Execute(null);

        var slave = Assert.Single(Assert.Single(vm.Plcs).ExportConfig().Slaves);
        Assert.Single(slave.Segments);
        Assert.Equal(Strings.Get("Sim_SegmentExists"), vm.SegmentStatusText);
    }

    [Fact]
    public void AddSegmentToPlc_同地址不同类型允许并存()
    {
        var vm = CreateVm();
        vm.NewPlcName = "PLC-A";
        vm.AddPlcCommand.Execute(null);
        vm.SegmentSlaveIdText = "1";
        vm.SegmentAreaIndex = 2;
        vm.SegmentStartText = "0";
        vm.SegmentCountText = "10";
        vm.AddSegmentToPlcCommand.Execute(null);

        vm.SegmentDataType = RegisterDataType.Float32;
        vm.SegmentCountText = "5";
        vm.AddSegmentToPlcCommand.Execute(null);

        var slave = Assert.Single(Assert.Single(vm.Plcs).ExportConfig().Slaves);
        Assert.Equal(2, slave.Segments.Count);
        Assert.Equal(RegisterDataType.UInt16, slave.Segments[0].DataType);
        Assert.Equal(RegisterDataType.Float32, slave.Segments[1].DataType);
        Assert.Null(vm.SegmentStatusText);
    }

    [Fact]
    public void AddSegmentToPlc_位区固定Bool类型()
    {
        var vm = CreateVm();
        vm.NewPlcName = "PLC-A";
        vm.AddPlcCommand.Execute(null);
        vm.SegmentSlaveIdText = "1";
        vm.SegmentAreaIndex = 0;
        vm.SegmentStartText = "0";
        vm.SegmentCountText = "8";

        Assert.Equal(RegisterDataType.Bool, vm.SegmentDataType);

        vm.AddSegmentToPlcCommand.Execute(null);

        var slave = Assert.Single(Assert.Single(vm.Plcs).ExportConfig().Slaves);
        Assert.Equal(RegisterDataType.Bool, slave.Segments[0].DataType);
    }

    [Fact]
    public void AddSegmentToPlc_从站不存在时自动创建()
    {
        var vm = CreateVm();
        vm.NewPlcName = "PLC-A";
        vm.AddPlcCommand.Execute(null);
        vm.SegmentSlaveIdText = "2";
        vm.SegmentAreaIndex = 0;
        vm.SegmentStartText = "100";
        vm.SegmentCountText = "4";

        vm.AddSegmentToPlcCommand.Execute(null);

        var slaves = Assert.Single(vm.Plcs).ExportConfig().Slaves;
        Assert.Equal((byte)2, slaves[0].UnitId);
        Assert.Equal(ModbusFunctionCode.ReadCoils, slaves[0].Segments[0].FunctionCode);
    }

    [Fact]
    public void 删除行_首元素_段起始后移数量减一()
    {
        var vm = CreateVm();
        vm.NewPlcName = "PLC-A";
        vm.AddPlcCommand.Execute(null);
        vm.SegmentSlaveIdText = "1";
        vm.SegmentAreaIndex = 2;
        vm.SegmentStartText = "0";
        vm.SegmentCountText = "10";
        vm.AddSegmentToPlcCommand.Execute(null);

        var plc = Assert.Single(vm.Plcs);
        plc.Rows[0].RemoveCommand.Execute(null);

        var segment = Assert.Single(plc.ExportConfig().Slaves[0].Segments);
        Assert.Equal((ushort)1, segment.Start);
        Assert.Equal((ushort)9, segment.Count);
        Assert.Equal(9, plc.Rows.Count);
    }

    [Fact]
    public void 删除行_中间元素_拆分为前后两段()
    {
        var vm = CreateVm();
        vm.NewPlcName = "PLC-A";
        vm.AddPlcCommand.Execute(null);
        vm.SegmentSlaveIdText = "1";
        vm.SegmentAreaIndex = 2;
        vm.SegmentStartText = "0";
        vm.SegmentCountText = "10";
        vm.AddSegmentToPlcCommand.Execute(null);

        var plc = Assert.Single(vm.Plcs);
        plc.Rows[5].RemoveCommand.Execute(null);

        var segments = plc.ExportConfig().Slaves[0].Segments;
        Assert.Equal(2, segments.Count);
        Assert.Equal((ushort)0, segments[0].Start);
        Assert.Equal((ushort)5, segments[0].Count);
        Assert.Equal((ushort)6, segments[1].Start);
        Assert.Equal((ushort)4, segments[1].Count);
        Assert.Equal(9, plc.Rows.Count);
    }

    [Fact]
    public void 删除行_末元素_数量减一()
    {
        var vm = CreateVm();
        vm.NewPlcName = "PLC-A";
        vm.AddPlcCommand.Execute(null);
        vm.SegmentSlaveIdText = "1";
        vm.SegmentAreaIndex = 2;
        vm.SegmentStartText = "0";
        vm.SegmentCountText = "10";
        vm.AddSegmentToPlcCommand.Execute(null);

        var plc = Assert.Single(vm.Plcs);
        plc.Rows[^1].RemoveCommand.Execute(null);

        var segment = Assert.Single(plc.ExportConfig().Slaves[0].Segments);
        Assert.Equal((ushort)0, segment.Start);
        Assert.Equal((ushort)9, segment.Count);
        Assert.Equal(9, plc.Rows.Count);
    }

    [Fact]
    public void 删除行_单元素段_整段移除()
    {
        var vm = CreateVm();
        vm.NewPlcName = "PLC-A";
        vm.AddPlcCommand.Execute(null);
        vm.SegmentSlaveIdText = "1";
        vm.SegmentAreaIndex = 2;
        vm.SegmentStartText = "0";
        vm.SegmentCountText = "1";
        vm.AddSegmentToPlcCommand.Execute(null);

        var plc = Assert.Single(vm.Plcs);
        plc.Rows[0].RemoveCommand.Execute(null);

        Assert.Empty(plc.ExportConfig().Slaves[0].Segments);
        Assert.Empty(plc.Rows);
    }

    [Fact]
    public void AddSegmentToPlc_未选择目标时拒绝()
    {
        var vm = CreateVm();

        vm.AddSegmentToPlcCommand.Execute(null);

        Assert.Empty(vm.Plcs);
        Assert.Equal(Strings.Get("Sim_NoTarget"), vm.SegmentStatusText);
    }

    private static PlcSimulatorViewModel CreateVm()
        => new(new NullDialogService(), new PollerProject());

    private sealed class NullDialogService : IDialogService
    {
        public Task<ConnectionDialogResult?> ShowConnectionDialogAsync(ConnectionDialogViewModel viewModel)
            => Task.FromResult<ConnectionDialogResult?>(null);

        public Task<bool> ShowConfirmAsync(string title, string message)
            => Task.FromResult(false);
    }
}
