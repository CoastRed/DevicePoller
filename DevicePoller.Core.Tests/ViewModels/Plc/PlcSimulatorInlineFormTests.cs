using System.Net.Sockets;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using DevicePoller.Core.Serial;
using DevicePoller.Localization;
using DevicePoller.Services;
using Xunit;
using DevicePoller.Core.Tests.TestDoubles;
using DevicePoller.ViewModels.Plc;


namespace DevicePoller.Core.Tests.ViewModels.Plc;

public sealed class PlcSimulatorInlineFormTests
{
    [Fact]
    public void AddPlc_TCP_创建卡片且无预置从站()
    {
        var vm = CreateVm();
        vm.NewPlcName = "PLC-A";

        vm.AddPlcCommand.Execute(null);

        Assert.Equal(LangStrings.Get("Sim_PlcAdded"), vm.AddPlcStatusText);
        var plc = Assert.Single(vm.Plcs);
        Assert.Equal("PLC-A", plc.Name);
        var config = plc.ExportConfig();
        Assert.Equal(ModbusTransport.Tcp, config.Protocol);
        Assert.Equal("127.0.0.1", config.Host);
        Assert.Equal(502, config.Port);
        Assert.Equal(RegisterWordOrder.ABCD, config.WordOrder);
        Assert.Empty(config.Slaves);
        Assert.Same(plc, vm.PointTargetPlc);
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
        Assert.Equal(LangStrings.Get("Sim_PlcNameExists"), vm.AddPlcStatusText);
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
        Assert.Equal(LangStrings.Get("Sim_PortExists"), vm.AddPlcStatusText);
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
    public void 串口候选_构造时不枚举_切到RTU时才通过枚举器获取()
    {
        // 移动端构造期若直接扫描串口会抛出访问被拒绝，因此必须延迟到切到 RTU 且经由可替换的枚举器
        var enumerator = new StubSerialPortEnumerator(new SerialPortInfo("COM7", "COM7"), new SerialPortInfo("COM3", "COM3"));
        var vm = new PlcSimulatorViewModel(new NullDialogService(), new PollerProject(), enumerator);

        Assert.Equal(0, enumerator.RefreshCount);
        Assert.Empty(vm.SerialPortNames);

        vm.NewPlcProtocolDisplay = ModbusTransportDisplay.Rtu;

        Assert.Equal(1, enumerator.RefreshCount);
        Assert.Equal(["COM7", "COM3"], vm.SerialPortNames);

        vm.NewPlcProtocolDisplay = ModbusTransportDisplay.Tcp;
        Assert.Equal(1, enumerator.RefreshCount);
    }

    [Fact]
    public void AddPointsToPlc_批量生成独立点位并自动建从站()
    {
        var vm = CreateVm();
        vm.NewPlcName = "PLC-A";
        vm.AddPlcCommand.Execute(null);
        vm.PointSlaveIdText = "1";
        vm.PointAreaIndex = 2;
        vm.PointStartText = "0";
        vm.PointCountText = "10";

        vm.AddPointsToPlcCommand.Execute(null);

        Assert.Null(vm.PointStatusText);
        var config = Assert.Single(vm.Plcs).ExportConfig();
        var slave = Assert.Single(config.Slaves);
        Assert.Equal((byte)1, slave.UnitId);
        Assert.Equal(10, config.Points.Count);
        Assert.All(config.Points, point =>
        {
            Assert.Equal((byte)1, point.UnitId);
            Assert.Equal(ModbusFunctionCode.ReadHoldingRegisters, point.FunctionCode);
            Assert.Equal(RegisterDataType.Int16, point.DataType);
        });
        Assert.Equal([0, 1, 2, 3, 4, 5, 6, 7, 8, 9], config.Points.Select(p => (int)p.Address).ToArray());
    }

    [Fact]
    public void AddPointsToPlc_完全相同点位重复添加时拒绝()
    {
        var vm = CreateVm();
        vm.NewPlcName = "PLC-A";
        vm.AddPlcCommand.Execute(null);
        vm.PointSlaveIdText = "1";
        vm.PointAreaIndex = 2;
        vm.PointStartText = "0";
        vm.PointCountText = "10";
        vm.AddPointsToPlcCommand.Execute(null);

        vm.AddPointsToPlcCommand.Execute(null);

        var config = Assert.Single(vm.Plcs).ExportConfig();
        Assert.Equal(10, config.Points.Count);
        Assert.Equal(LangStrings.Get("Sim_PointExists"), vm.PointStatusText);
    }

    [Fact]
    public void AddPointsToPlc_同地址不同类型允许并存()
    {
        var vm = CreateVm();
        vm.NewPlcName = "PLC-A";
        vm.AddPlcCommand.Execute(null);
        vm.PointSlaveIdText = "1";
        vm.PointAreaIndex = 2;
        vm.PointStartText = "0";
        vm.PointCountText = "10";
        vm.AddPointsToPlcCommand.Execute(null);

        vm.PointDataType = RegisterDataType.Float32;
        vm.PointCountText = "5";
        vm.AddPointsToPlcCommand.Execute(null);

        var config = Assert.Single(vm.Plcs).ExportConfig();
        Assert.Equal(15, config.Points.Count);
        Assert.Equal(10, config.Points.Count(p => p.DataType == RegisterDataType.Int16));
        Assert.Equal(5, config.Points.Count(p => p.DataType == RegisterDataType.Float32));
        Assert.Null(vm.PointStatusText);
    }

    [Fact]
    public void AddPointsToPlc_位区固定Bool类型()
    {
        var vm = CreateVm();
        vm.NewPlcName = "PLC-A";
        vm.AddPlcCommand.Execute(null);
        vm.PointSlaveIdText = "1";
        vm.PointAreaIndex = 0;
        vm.PointStartText = "0";
        vm.PointCountText = "8";

        Assert.Equal(RegisterDataType.Bool, vm.PointDataType);

        vm.AddPointsToPlcCommand.Execute(null);

        var config = Assert.Single(vm.Plcs).ExportConfig();
        Assert.Equal(8, config.Points.Count);
        Assert.All(config.Points, point => Assert.Equal(RegisterDataType.Bool, point.DataType));
    }

    [Fact]
    public void AddPointsToPlc_从站不存在时自动创建()
    {
        var vm = CreateVm();
        vm.NewPlcName = "PLC-A";
        vm.AddPlcCommand.Execute(null);
        vm.PointSlaveIdText = "2";
        vm.PointAreaIndex = 0;
        vm.PointStartText = "100";
        vm.PointCountText = "4";

        vm.AddPointsToPlcCommand.Execute(null);

        var config = Assert.Single(vm.Plcs).ExportConfig();
        var slave = Assert.Single(config.Slaves);
        Assert.Equal((byte)2, slave.UnitId);
        Assert.All(config.Points, point =>
        {
            Assert.Equal((byte)2, point.UnitId);
            Assert.Equal(ModbusFunctionCode.ReadCoils, point.FunctionCode);
        });
    }

    [Fact]
    public void 删除行_仅删除对应独立点位()
    {
        var vm = CreateVm();
        vm.NewPlcName = "PLC-A";
        vm.AddPlcCommand.Execute(null);
        vm.PointSlaveIdText = "1";
        vm.PointAreaIndex = 2;
        vm.PointStartText = "0";
        vm.PointCountText = "10";
        vm.AddPointsToPlcCommand.Execute(null);

        var plc = Assert.Single(vm.Plcs);
        plc.Rows[5].RemoveCommand.Execute(null);

        var config = plc.ExportConfig();
        Assert.Equal(9, config.Points.Count);
        Assert.DoesNotContain(config.Points, point => point.Address == 5);
        Assert.Equal(9, plc.Rows.Count);
        Assert.Single(config.Slaves);
    }

    [Fact]
    public void 删除行_单元素点位_定义移除但原始存储保留()
    {
        var vm = CreateVm();
        vm.NewPlcName = "PLC-A";
        vm.AddPlcCommand.Execute(null);
        vm.PointSlaveIdText = "1";
        vm.PointAreaIndex = 2;
        vm.PointDataType = RegisterDataType.UInt16;
        vm.PointStartText = "0";
        vm.PointCountText = "1";
        vm.AddPointsToPlcCommand.Execute(null);

        var plc = Assert.Single(vm.Plcs);
        plc.Rows[0].ValueText = "32767";
        plc.Rows[0].RemoveCommand.Execute(null);

        var config = plc.ExportConfig();
        Assert.Empty(config.Points);
        Assert.Empty(plc.Rows);
        Assert.Equal((ushort)32767, Assert.Single(config.Slaves).HoldingRegisterValues[0]);
    }

    [Fact]
    public void AddPointsToPlc_未选择目标时拒绝()
    {
        var vm = CreateVm();

        vm.AddPointsToPlcCommand.Execute(null);

        Assert.Empty(vm.Plcs);
        Assert.Equal(LangStrings.Get("Sim_NoTarget"), vm.PointStatusText);
    }

    [Fact]
    public void 区类型切换_与客户端读取区联动一致()
    {
        var vm = CreateVm();

        // 固定全量类型（含 Bool，与客户端读取区同集），默认 Int16
        Assert.Equal(ConnectionViewModel.ReadDataTypeOptions, PlcSimulatorViewModel.PointDataTypeOptions);
        Assert.Equal(RegisterDataType.Int16, vm.PointDataType);

        // 切到线圈（位区）：自动选 Bool
        vm.PointAreaIndex = 0;
        Assert.Equal(RegisterDataType.Bool, vm.PointDataType);

        // 切回保持寄存器区：Bool 自动恢复 Int16
        vm.PointAreaIndex = 2;
        Assert.Equal(RegisterDataType.Int16, vm.PointDataType);

        // 切到离散输入（位区）再切到输入寄存器区：行为一致
        vm.PointAreaIndex = 1;
        Assert.Equal(RegisterDataType.Bool, vm.PointDataType);
        vm.PointAreaIndex = 3;
        Assert.Equal(RegisterDataType.Int16, vm.PointDataType);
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
    public void 添加点位_带名称_单元素与多元素命名()
    {
        var vm = CreateVm();
        vm.NewPlcName = "PLC-N";
        vm.AddPlcCommand.Execute(null);
        vm.PointSlaveIdText = "1";
        vm.PointAreaIndex = 2;
        vm.PointStartText = "0";
        vm.PointCountText = "1";
        vm.PointNameText = "温度";
        vm.AddPointsToPlcCommand.Execute(null);
        Assert.Null(vm.PointStatusText);
        Assert.Equal(string.Empty, vm.PointNameText);

        vm.PointDataType = RegisterDataType.Float32;
        vm.PointStartText = "10";
        vm.PointCountText = "3";
        vm.PointNameText = "电流";
        vm.AddPointsToPlcCommand.Execute(null);

        var rows = Assert.Single(vm.Plcs).Rows;
        Assert.Equal("温度", rows[0].PointName);
        Assert.Equal(["电流-1", "电流-2", "电流-3"],
            rows.Where(r => r.PointName.StartsWith("电流", StringComparison.Ordinal)).Select(r => r.PointName).ToArray());
    }

    [Fact]
    public void 点位表_按从站区类型地址数据类型排序()
    {
        var vm = CreateVm();
        vm.NewPlcName = "PLC-S";
        vm.AddPlcCommand.Execute(null);

        // 先建从站 2 的保持寄存器，再建从站 1，制造乱序
        vm.PointSlaveIdText = "2";
        vm.PointAreaIndex = 2;
        vm.PointStartText = "0";
        vm.PointCountText = "1";
        vm.AddPointsToPlcCommand.Execute(null);

        vm.PointSlaveIdText = "1";
        vm.PointAreaIndex = 0;
        vm.PointStartText = "0";
        vm.PointCountText = "2";
        vm.AddPointsToPlcCommand.Execute(null);

        // 同地址两种类型：Float32 先加、Int16 后加，排序后 Int16 应在前
        vm.PointAreaIndex = 2;
        vm.PointStartText = "5";
        vm.PointDataType = RegisterDataType.Float32;
        vm.PointCountText = "1";
        vm.AddPointsToPlcCommand.Execute(null);
        vm.PointDataType = RegisterDataType.Int16;
        vm.AddPointsToPlcCommand.Execute(null);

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
    public void 添加点位_重复提示已配置中文文案()
    {
        // 键缺失时 Get 返回键名本身；断言已提供真实翻译，防止再出现英文键名
        Assert.NotEqual("Sim_PointExists", LangStrings.Get("Sim_PointExists"));
    }

    [Fact]
    public void 新建PLC_行内校验随输入变化并与提交结果同源()
    {
        var vm = CreateVm();
        Assert.Equal(LangStrings.Get("Sim_PlcNameRequired"), vm.NewPlcNameError);
        Assert.Null(vm.NewPlcPortError);
        Assert.Null(vm.NewPlcMaxUnitError);
        Assert.False(vm.CanAddPlc);

        vm.AddPlcCommand.Execute(null);
        Assert.Equal(LangStrings.Get("Sim_PlcNameRequired"), vm.AddPlcStatusText);
        Assert.Empty(vm.Plcs);

        vm.NewPlcName = "PLC-A";
        Assert.Null(vm.NewPlcNameError);
        Assert.True(vm.CanAddPlc);

        vm.NewPlcPort = "70000";
        Assert.Equal(LangStrings.Get("Sim_PortInvalid"), vm.NewPlcPortError);
        Assert.False(vm.CanAddPlc);
        vm.NewPlcPort = "502";

        vm.NewPlcMaxUnitText = "0";
        Assert.Equal(LangStrings.Get("Sim_MaxUnitInvalid"), vm.NewPlcMaxUnitError);
        Assert.False(vm.CanAddPlc);
        vm.AddPlcCommand.Execute(null);
        Assert.Equal(LangStrings.Get("Sim_MaxUnitInvalid"), vm.AddPlcStatusText);
        vm.NewPlcMaxUnitText = "32";
        Assert.True(vm.CanAddPlc);

        vm.AddPlcCommand.Execute(null);
        var plc = Assert.Single(vm.Plcs);
        Assert.Equal(LangStrings.Get("Sim_PlcAdded"), vm.AddPlcStatusText);
        Assert.Same(plc, vm.PointTargetPlc);
        Assert.Same(vm, plc.Page);

        // 新建后名称被清空（重新计算为"请输入名称"），同名 / 同端口被拒时行内文案与状态文案一致
        Assert.Equal(LangStrings.Get("Sim_PlcNameRequired"), vm.NewPlcNameError);
        vm.NewPlcName = "plc-a";
        Assert.Equal(LangStrings.Get("Sim_PlcNameExists"), vm.NewPlcNameError);
        vm.NewPlcName = "PLC-B";
        Assert.Null(vm.NewPlcNameError);
        vm.NewPlcPort = "503";
        Assert.Null(vm.NewPlcPortError);
        vm.NewPlcPort = "502";
        Assert.Equal(LangStrings.Get("Sim_PortExists"), vm.NewPlcPortError);
        Assert.False(vm.CanAddPlc);
        vm.AddPlcCommand.Execute(null);
        Assert.Equal(LangStrings.Get("Sim_PortExists"), vm.AddPlcStatusText);
        Assert.Single(vm.Plcs);
    }

    [Fact]
    public void 新建PLC_桌面默认端口为502且1024以下不触发移动系统限制()
    {
        var vm = CreateVm();

        // 测试宿主为桌面系统：默认端口沿用 Modbus 标准 502，1024 以下端口不触发移动系统的特权端口限制
        Assert.Equal("502", vm.NewPlcPort);
        vm.NewPlcName = "PLC-A";
        vm.NewPlcPort = "501";
        Assert.Null(vm.NewPlcPortError);
        Assert.True(vm.CanAddPlc);
    }

    [Fact]
    public void 启动失败_绑定1024以下端口被系统拒绝时给出改端口提示()
    {
        var denied = new SocketException((int)SocketError.AccessDenied);
        var tcp502 = new SimulatedServerConfig { Port = 502 };

        Assert.Equal(LangStrings.Format("Sim_StartPortDenied", 502), VirtualPlcViewModel.ResolveStartFailureText(denied, tcp502));
        // 包装在其它异常内部的套接字拒绝同样识别
        Assert.Equal(
            LangStrings.Format("Sim_StartPortDenied", 502),
            VirtualPlcViewModel.ResolveStartFailureText(new InvalidOperationException("wrapper", denied), tcp502));

        // 1024 以上端口的拒绝访问、非套接字异常、RTU 均沿用异常原文
        Assert.Equal(
            LangStrings.Format("Sim_StartFailed", denied.Message),
            VirtualPlcViewModel.ResolveStartFailureText(denied, new SimulatedServerConfig { Port = 1502 }));
        Assert.Equal(
            LangStrings.Format("Sim_StartFailed", "boom"),
            VirtualPlcViewModel.ResolveStartFailureText(new InvalidOperationException("boom"), tcp502));
        Assert.Equal(
            LangStrings.Format("Sim_StartFailed", denied.Message),
            VirtualPlcViewModel.ResolveStartFailureText(denied, new SimulatedServerConfig { Protocol = ModbusTransport.Rtu, Port = 502 }));
    }

    [Fact]
    public void 添加点位_行内校验随输入变化并与提交结果同源()
    {
        var vm = CreateVm();
        Assert.False(vm.CanAddPoints);

        vm.NewPlcName = "PLC-A";
        vm.AddPlcCommand.Execute(null);
        Assert.True(vm.CanAddPoints);
        Assert.Null(vm.PointSlaveIdError);

        vm.PointSlaveIdText = "0";
        Assert.Equal(LangStrings.Format("Val_SlaveIdRange", 1, 247), vm.PointSlaveIdError);
        vm.PointSlaveIdText = "300";
        Assert.NotNull(vm.PointSlaveIdError);
        vm.PointSlaveIdText = "1";

        vm.PointStartText = "x";
        Assert.Equal(LangStrings.Get("Val_AddressRange"), vm.PointStartError);
        Assert.False(vm.CanAddPoints);
        vm.PointStartText = "0";

        vm.PointCountText = "0";
        Assert.Equal(LangStrings.Get("Val_CountRange"), vm.PointCountError);
        Assert.False(vm.CanAddPoints);
        vm.PointCountText = "5";
        Assert.True(vm.CanAddPoints);

        vm.AddPointsToPlcCommand.Execute(null);
        Assert.Null(vm.PointStatusText);
        Assert.Equal(5, Assert.Single(vm.Plcs).Rows.Count);

        // 同起点再加 3 个全部重复：状态文案与桌面一致
        vm.PointStartText = "2";
        vm.PointCountText = "3";
        vm.AddPointsToPlcCommand.Execute(null);
        Assert.Equal(LangStrings.Get("Sim_PointExists"), vm.PointStatusText);
        Assert.Equal(5, Assert.Single(vm.Plcs).Rows.Count);

        // 位区数据类型固定 Bool；手动改回寄存器类型则行内提示不匹配且不可提交
        vm.PointAreaIndex = 0;
        Assert.Equal(RegisterDataType.Bool, vm.PointDataType);
        Assert.Null(vm.PointTypeError);
        vm.PointDataType = RegisterDataType.Int16;
        Assert.Equal(LangStrings.Get("Mon_TypeMismatch"), vm.PointTypeError);
        Assert.False(vm.CanAddPoints);

        // 线圈切到离散输入时数据类型不变，类型匹配校验仍要刷新
        vm.PointDataType = RegisterDataType.Bool;
        vm.PointAreaIndex = 1;
        Assert.Null(vm.PointTypeError);
        Assert.True(vm.CanAddPoints);
    }
    private static PlcSimulatorViewModel CreateVm()
        => new(new NullDialogService(), new PollerProject());
}
