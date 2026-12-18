using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using DevicePoller.Localization;
using DevicePoller.Services;
using Xunit;
using DevicePoller.Core.Tests.TestDoubles;
using DevicePoller.ViewModels.Plc;


namespace DevicePoller.Core.Tests.ViewModels.Plc;

public sealed class PlcSimulatorPointModelTests : IDisposable
{
    #region 字段与工程持久化

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"DevicePollerPoints_{Guid.NewGuid():N}.json");

    [Fact]
    public void Save与Load_点位定义与从站原始值分开往返()
    {
        var project = new PollerProject
        {
            Simulator = new SimulatorConfig
            {
                Servers =
                [
                    new SimulatedServerConfig
                    {
                        Name = "PLC-P",
                        Points =
                        [
                            new SimulatedPointConfig
                            {
                                UnitId = 2,
                                Name = "温度",
                                FunctionCode = ModbusFunctionCode.ReadHoldingRegisters,
                                Address = 100,
                                DataType = RegisterDataType.Float32,
                            },
                            new SimulatedPointConfig
                            {
                                UnitId = 2,
                                FunctionCode = ModbusFunctionCode.ReadHoldingRegisters,
                                Address = 100,
                                DataType = RegisterDataType.UInt16,
                            },
                        ],
                        Slaves =
                        [
                            new SimulatedSlaveStorageConfig
                            {
                                UnitId = 2,
                                CoilValues = new Dictionary<ushort, bool> { [3] = true },
                                HoldingRegisterValues = new Dictionary<ushort, ushort> { [100] = 0x4121, [101] = 0xF000 },
                            },
                        ],
                    },
                ],
            },
        };

        PollerProjectStore.Save(project, _path);
        var loaded = PollerProjectStore.Load(_path);

        var server = Assert.Single(loaded.Simulator.Servers);
        Assert.Equal(2, server.Points.Count);
        Assert.Equal("温度", server.Points[0].Name);
        Assert.Equal((byte)2, server.Points[0].UnitId);
        Assert.Equal((ushort)100, server.Points[0].Address);
        Assert.Equal(RegisterDataType.Float32, server.Points[0].DataType);
        Assert.Equal(RegisterDataType.UInt16, server.Points[1].DataType);

        var slave = Assert.Single(server.Slaves);
        Assert.Equal((byte)2, slave.UnitId);
        Assert.True(slave.CoilValues[3]);
        Assert.Equal((ushort)0x4121, slave.HoldingRegisterValues[100]);
        Assert.Equal((ushort)0xF000, slave.HoldingRegisterValues[101]);
    }

    #endregion

    #region 添加与删除点位

    [Fact]
    public void AddPointsToPlc_批量展开为独立持久化点位()
    {
        var vm = CreateVm();
        vm.NewPlcName = "PLC-A";
        vm.AddPlcCommand.Execute(null);
        vm.PointSlaveIdText = "1";
        vm.PointAreaIndex = 2;
        vm.PointDataType = RegisterDataType.Float32;
        vm.PointStartText = "10";
        vm.PointCountText = "3";
        vm.PointNameText = "电流";

        vm.AddPointsToPlcCommand.Execute(null);

        Assert.Null(vm.PointStatusText);
        var config = Assert.Single(vm.Plcs).ExportConfig();
        Assert.Equal(
        [
            ("电流-1", (ushort)10),
            ("电流-2", (ushort)12),
            ("电流-3", (ushort)14),
        ], config.Points.Select(p => (p.Name, p.Address)).ToArray());
        Assert.All(config.Points, p =>
        {
            Assert.Equal((byte)1, p.UnitId);
            Assert.Equal(ModbusFunctionCode.ReadHoldingRegisters, p.FunctionCode);
            Assert.Equal(RegisterDataType.Float32, p.DataType);
        });
        Assert.Single(config.Slaves);
    }

    [Fact]
    public void AddPointsToPlc_重复点位时整批拒绝()
    {
        var vm = CreateVm();
        vm.NewPlcName = "PLC-A";
        vm.AddPlcCommand.Execute(null);
        vm.PointSlaveIdText = "1";
        vm.PointAreaIndex = 2;
        vm.PointStartText = "0";
        vm.PointCountText = "3";
        vm.AddPointsToPlcCommand.Execute(null);

        vm.PointStartText = "2";
        vm.PointCountText = "2";
        vm.AddPointsToPlcCommand.Execute(null);

        Assert.NotNull(vm.PointStatusText);
        var config = Assert.Single(vm.Plcs).ExportConfig();
        Assert.Equal(3, config.Points.Count);
    }

    [Fact]
    public void 点位删除_只删除定义并保留原始值()
    {
        var vm = CreateVm();
        vm.NewPlcName = "PLC-A";
        vm.AddPlcCommand.Execute(null);
        vm.PointSlaveIdText = "1";
        vm.PointAreaIndex = 2;
        vm.PointDataType = RegisterDataType.UInt16;
        vm.PointStartText = "0";
        vm.PointCountText = "1";
        vm.PointNameText = "原始";
        vm.AddPointsToPlcCommand.Execute(null);

        var row = Assert.Single(Assert.Single(vm.Plcs).Rows);
        row.ValueText = "65535";
        row.RemoveCommand.Execute(null);

        var config = Assert.Single(vm.Plcs).ExportConfig();
        Assert.Empty(config.Points);
        var slave = Assert.Single(config.Slaves);
        Assert.Equal((ushort)65535, slave.HoldingRegisterValues[0]);
    }

    [Fact]
    public void 点位改名_更新持久化定义并保留原始值()
    {
        var vm = CreateVm();
        vm.NewPlcName = "PLC-A";
        vm.AddPlcCommand.Execute(null);
        vm.PointSlaveIdText = "1";
        vm.PointAreaIndex = 2;
        vm.PointDataType = RegisterDataType.UInt16;
        vm.PointStartText = "100";
        vm.PointCountText = "1";
        vm.PointNameText = "原始";
        vm.AddPointsToPlcCommand.Execute(null);

        var plc = Assert.Single(vm.Plcs);
        var row = Assert.Single(plc.Rows);
        row.ValueText = "32767";
        row.PointName = "  已改名  ";

        var config = plc.ExportConfig();
        var point = Assert.Single(config.Points);
        Assert.Equal("已改名", point.Name);
        Assert.Equal("已改名", row.PointName);
        Assert.Equal((ushort)32767, Assert.Single(config.Slaves).HoldingRegisterValues[100]);
    }

    [Fact]
    public void 点位改名_同步脚本点位与步骤展示()
    {
        var vm = CreateVm();
        vm.NewPlcName = "PLC-A";
        vm.AddPlcCommand.Execute(null);
        vm.PointSlaveIdText = "1";
        vm.PointAreaIndex = 2;
        vm.PointStartText = "100";
        vm.PointCountText = "1";
        vm.PointNameText = "原始";
        vm.AddPointsToPlcCommand.Execute(null);
        vm.NewWriteScriptName = "启动";
        vm.AddWriteScriptCommand.Execute(null);
        vm.SelectedWritePoint = vm.WritePointOptions.Single();
        vm.NewWriteStepValueText = "12";
        vm.AddWriteStepCommand.Execute(null);
        var script = Assert.Single(vm.WriteScripts);

        var row = Assert.Single(vm.Plcs.Single().Rows);
        row.PointName = "新温度";

        var option = Assert.Single(vm.WritePointOptions);
        Assert.Equal("新温度", option.Row.PointName);
        Assert.StartsWith("新温度", option.Display, StringComparison.Ordinal);
        Assert.False(script.Steps[0].IsPointMissing);
        Assert.Equal("新温度", script.Steps[0].PointNameDisplay);
    }

    [Fact]
    public void 同地址不同类型_共享从站原始寄存器()
    {
        var vm = CreateVm();
        vm.NewPlcName = "PLC-A";
        vm.AddPlcCommand.Execute(null);
        vm.PointSlaveIdText = "1";
        vm.PointAreaIndex = 2;
        vm.PointStartText = "0";
        vm.PointCountText = "1";
        vm.PointDataType = RegisterDataType.UInt16;
        vm.PointNameText = "字";
        vm.AddPointsToPlcCommand.Execute(null);

        vm.PointDataType = RegisterDataType.Float32;
        vm.PointNameText = "浮点";
        vm.AddPointsToPlcCommand.Execute(null);

        var rows = Assert.Single(vm.Plcs).Rows;
        var u16Row = Assert.Single(rows, r => r.DataType == RegisterDataType.UInt16);
        var floatRow = Assert.Single(rows, r => r.DataType == RegisterDataType.Float32);
        u16Row.ValueText = "1";

        var config = Assert.Single(vm.Plcs).ExportConfig();
        var slave = Assert.Single(config.Slaves);
        Assert.Equal((ushort)1, slave.HoldingRegisterValues[0]);
        Assert.NotEqual("0", floatRow.ValueText);
    }

    [Fact]
    public async Task 带确认删除点位_未确认时保留_确认后移除并重建行()
    {
        var keepDialog = new NullDialogService();
        var keepVm = new PlcSimulatorViewModel(keepDialog, new PollerProject());
        SetupTwoPoints(keepVm);
        var keepPlc = Assert.Single(keepVm.Plcs);
        var keepRow = keepPlc.Rows[0];
        Assert.True(keepPlc.RequestRemovePointCommand.CanExecute(keepRow));

        await keepPlc.RequestRemovePointCommand.ExecuteAsync(keepRow);

        Assert.Equal(2, keepPlc.Rows.Count);
        Assert.Equal(LangStrings.Get("Mobile_DeletePointTitle"), keepDialog.LastConfirmTitle);
        Assert.Equal(LangStrings.Format("Mobile_DeletePointMessage", keepRow.PointName), keepDialog.LastConfirmMessage);

        var removeVm = new PlcSimulatorViewModel(new NullDialogService(confirm: true), new PollerProject());
        SetupTwoPoints(removeVm);
        var removePlc = Assert.Single(removeVm.Plcs);
        var removeRow = removePlc.Rows[0];
        var saved = 0;
        removeVm.ProjectChanged += (_, _) => saved++;

        await removePlc.RequestRemovePointCommand.ExecuteAsync(removeRow);

        var remaining = Assert.Single(removePlc.Rows);
        Assert.NotSame(removeRow, remaining);
        Assert.Single(removePlc.ExportConfig().Points);
        Assert.Equal(1, saved);
    }

    [Fact]
    public async Task 带确认删除点位_PLC运行中不可执行且不弹确认()
    {
        var dialog = new NullDialogService(confirm: true);
        var vm = new PlcSimulatorViewModel(dialog, new PollerProject());
        SetupTwoPoints(vm);
        var plc = Assert.Single(vm.Plcs);
        var row = plc.Rows[0];

        plc.IsRunning = true;

        Assert.False(plc.RequestRemovePointCommand.CanExecute(row));
        await plc.RequestRemovePointCommand.ExecuteAsync(row);
        Assert.Equal(2, plc.Rows.Count);
        Assert.Null(dialog.LastConfirmTitle);
    }

    // 新建一个 PLC 并添加两个点位
    private static void SetupTwoPoints(PlcSimulatorViewModel vm)
    {
        vm.NewPlcName = "PLC-A";
        vm.AddPlcCommand.Execute(null);
        vm.PointNameText = "点位";
        vm.PointCountText = "2";
        vm.AddPointsToPlcCommand.Execute(null);
    }

    #endregion

    #region 测试辅助

    private static PlcSimulatorViewModel CreateVm()
        => new(new NullDialogService(), new PollerProject());

    #endregion

    #region 生命周期

    public void Dispose()
    {
        if (File.Exists(_path))
        {
            File.Delete(_path);
        }
    }

    #endregion
}
