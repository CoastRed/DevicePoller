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
        Assert.Equal(RegisterDataType.Int16, slave.Segments[0].DataType);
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

    [Fact]
    public void 区类型切换_与客户端读取区联动一致()
    {
        var vm = CreateVm();

        // 固定全量类型（含 Bool，与客户端读取区同集），默认 Int16
        Assert.Equal(ConnectionViewModel.ReadDataTypeOptions, PlcSimulatorViewModel.SegmentDataTypeOptions);
        Assert.Equal(RegisterDataType.Int16, vm.SegmentDataType);

        // 切到线圈（位区）：自动选 Bool
        vm.SegmentAreaIndex = 0;
        Assert.Equal(RegisterDataType.Bool, vm.SegmentDataType);

        // 切回保持寄存器区：Bool 自动恢复 Int16
        vm.SegmentAreaIndex = 2;
        Assert.Equal(RegisterDataType.Int16, vm.SegmentDataType);

        // 切到离散输入（位区）再切到输入寄存器区：行为一致
        vm.SegmentAreaIndex = 1;
        Assert.Equal(RegisterDataType.Bool, vm.SegmentDataType);
        vm.SegmentAreaIndex = 3;
        Assert.Equal(RegisterDataType.Int16, vm.SegmentDataType);
    }

    [Fact]
    public void 卡片展开收起_默认展开且状态可切换()
    {
        var vm = CreateVm();
        vm.NewPlcName = "PLC-E";
        vm.AddPlcCommand.Execute(null);
        var plc = Assert.Single(vm.Plcs);

        Assert.True(plc.IsExpanded);

        plc.ToggleExpandedCommand.Execute(null);
        Assert.False(plc.IsExpanded);

        plc.ToggleExpandedCommand.Execute(null);
        Assert.True(plc.IsExpanded);
    }

    [Fact]
    public void 卡片头_显示字序说明()
    {
        var vm = CreateVm();
        vm.NewPlcName = "PLC-W";
        vm.NewPlcWordOrder = RegisterWordOrder.CDAB;

        vm.AddPlcCommand.Execute(null);

        Assert.Equal("CDAB", Assert.Single(vm.Plcs).WordOrderDisplay);
    }

    [Fact]
    public void 添加区段_带点位名称_单元素与多元素命名()
    {
        var vm = CreateVm();
        vm.NewPlcName = "PLC-N";
        vm.AddPlcCommand.Execute(null);
        vm.SegmentSlaveIdText = "1";
        vm.SegmentAreaIndex = 2;
        vm.SegmentStartText = "0";
        vm.SegmentCountText = "1";
        vm.SegmentNameText = "温度";
        vm.AddSegmentToPlcCommand.Execute(null);
        Assert.Null(vm.SegmentStatusText);
        Assert.Equal(string.Empty, vm.SegmentNameText);

        vm.SegmentDataType = RegisterDataType.Float32;
        vm.SegmentStartText = "10";
        vm.SegmentCountText = "3";
        vm.SegmentNameText = "电流";
        vm.AddSegmentToPlcCommand.Execute(null);

        var rows = Assert.Single(vm.Plcs).Rows;
        Assert.Equal("温度", rows[0].PointName);
        Assert.Equal(["电流-1", "电流-2", "电流-3"],
            rows.Where(r => r.PointName.StartsWith("电流", StringComparison.Ordinal)).Select(r => r.PointName).ToArray());
    }

    [Fact]
    public void 区段表_按从站区类型地址数据类型排序()
    {
        var vm = CreateVm();
        vm.NewPlcName = "PLC-S";
        vm.AddPlcCommand.Execute(null);

        // 先建从站 2 的保持寄存器，再建从站 1，制造乱序
        vm.SegmentSlaveIdText = "2";
        vm.SegmentAreaIndex = 2;
        vm.SegmentStartText = "0";
        vm.SegmentCountText = "1";
        vm.AddSegmentToPlcCommand.Execute(null);

        vm.SegmentSlaveIdText = "1";
        vm.SegmentAreaIndex = 0;
        vm.SegmentStartText = "0";
        vm.SegmentCountText = "2";
        vm.AddSegmentToPlcCommand.Execute(null);

        // 同地址两种类型：Float32 先加、Int16 后加，排序后 Int16 应在前
        vm.SegmentAreaIndex = 2;
        vm.SegmentStartText = "5";
        vm.SegmentDataType = RegisterDataType.Float32;
        vm.SegmentCountText = "1";
        vm.AddSegmentToPlcCommand.Execute(null);
        vm.SegmentDataType = RegisterDataType.Int16;
        vm.AddSegmentToPlcCommand.Execute(null);

        var rows = Assert.Single(vm.Plcs).Rows;
        Assert.Equal(5, rows.Count);
        Assert.Equal((byte)1, rows[0].SlaveId);
        Assert.Equal(ModbusFunctionCode.ReadCoils, rows[0].FunctionCode);
        Assert.Equal((byte)1, rows[1].SlaveId);
        Assert.Equal(ModbusFunctionCode.ReadCoils, rows[1].FunctionCode);
        Assert.Equal(ModbusFunctionCode.ReadHoldingRegisters, rows[2].FunctionCode);
        Assert.Equal(RegisterDataType.Int16, rows[2].DataType);
        Assert.Equal(RegisterDataType.Float32, rows[3].DataType);
        Assert.Equal((byte)2, rows[4].SlaveId);
    }

    [Fact]
    public void 添加区段_重复提示已配置中文文案()
    {
        // 键缺失时 Get 返回键名本身；断言已提供真实翻译，防止再出现英文键名
        Assert.NotEqual("Sim_SegmentExists", Strings.Get("Sim_SegmentExists"));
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
