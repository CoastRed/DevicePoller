using System.Net;
using System.Net.Sockets;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using DevicePoller.Services;
using DevicePoller.ViewModels;
using Xunit;

namespace DevicePoller.Core.Tests.ViewModels;

public sealed class PlcSimulatorPointScriptDialogTests : IDisposable
{
    #region 字段与生命周期

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"DevicePollerPointScriptDialog_{Guid.NewGuid():N}.json");

    public void Dispose()
    {
        if (File.Exists(_path))
        {
            File.Delete(_path);
        }
    }

    #endregion

    #region 弹框编辑

    [Fact]
    public void 打开脚本弹框_仅列出同一PLC目标点位()
    {
        using var vm = CreateVm();
        AddPlc(vm, "PLC-A", GetFreePort(), 3);
        AddPlc(vm, "PLC-B", GetFreePort(), 2);
        var plcA = vm.Plcs[0];
        vm.OpenPointScriptCommand.Execute(plcA.Rows[0]);

        Assert.True(vm.IsPointScriptDialogOpen);
        Assert.NotNull(vm.SelectedScriptPoint);
        Assert.Equal(3, vm.SelectedScriptPoint!.TargetOptions.Count);
        Assert.All(vm.SelectedScriptPoint.TargetOptions, option => Assert.Equal("PLC-A", option.Plc.Name));
        Assert.Contains("PLC-A", vm.SelectedScriptPoint.SourceDetail, StringComparison.Ordinal);
        Assert.Contains("ushort", vm.SelectedScriptPoint.SourceDetail, StringComparison.Ordinal);
    }

    [Fact]
    public void 点位行脚本命令_打开页面弹框()
    {
        using var vm = CreateVm();
        AddPlc(vm, "PLC-A", GetFreePort(), 1);
        var plc = vm.Plcs.Single();

        plc.Rows[0].OpenScriptCommand.Execute(null);

        Assert.True(vm.IsPointScriptDialogOpen);
        Assert.NotNull(vm.SelectedScriptPoint);
    }

    [Fact]
    public void 保存脚本弹框_生成随机脚本和触发同步流程()
    {
        using var vm = CreateVm();
        AddPlc(vm, "PLC-A", GetFreePort(), 3);
        var plc = vm.Plcs.Single();
        vm.OpenPointScriptCommand.Execute(plc.Rows[0]);
        var editor = vm.SelectedScriptPoint!;
        editor.RandomEnabled = true;
        editor.RandomIntervalText = "1000";
        editor.RandomMinText = "1";
        editor.RandomMaxText = "9";

        editor.AddTriggerCommand.Execute(null);
        var trigger = editor.TriggerScripts.Single();
        trigger.ConditionOperatorIndex = 0;
        trigger.ConditionValueText = "1";
        trigger.Steps[0].SelectedTarget = FindTarget(editor, plc.Rows[1]);
        trigger.Steps[0].ValueExpression = "2";
        trigger.AddDelayStepCommand.Execute(null);
        trigger.AddWriteStepCommand.Execute(null);
        trigger.Steps[2].SelectedTarget = FindTarget(editor, plc.Rows[2]);
        trigger.Steps[2].ValueExpression = "5";

        editor.SaveCommand.Execute(null);

        Assert.False(vm.IsPointScriptDialogOpen);
        var script = plc.ExportConfig().Points[0].Script;
        Assert.NotNull(script);
        Assert.True(script!.RandomChange!.Enabled);
        Assert.Equal(1000, script.RandomChange.IntervalMilliseconds);
        var savedTrigger = Assert.Single(script.TriggerScripts);
        Assert.Equal("1", savedTrigger.ValueText);
        Assert.Equal(3, savedTrigger.Steps.Count);
        Assert.Equal(SimulatorPointStepType.Write, savedTrigger.Steps[0].StepType);
        Assert.Equal((ushort)1, savedTrigger.Steps[0].TargetAddress);
        Assert.Equal("2", savedTrigger.Steps[0].ValueExpression);
        Assert.Equal(SimulatorPointStepType.Delay, savedTrigger.Steps[1].StepType);
        Assert.Equal(1000, savedTrigger.Steps[1].DelayMilliseconds);
        Assert.Equal(SimulatorPointStepType.Write, savedTrigger.Steps[2].StepType);
        Assert.Equal((ushort)2, savedTrigger.Steps[2].TargetAddress);
        Assert.Equal("5", savedTrigger.Steps[2].ValueExpression);
    }

    [Fact]
    public void 保存脚本弹框_流程名称重复时保留弹框()
    {
        using var vm = CreateVm();
        AddPlc(vm, "PLC-A", GetFreePort(), 1);
        var plc = vm.Plcs.Single();
        vm.OpenPointScriptCommand.Execute(plc.Rows[0]);
        var editor = vm.SelectedScriptPoint!;
        editor.AddTriggerCommand.Execute(null);
        editor.TriggerScripts[0].NameText = "启动";
        editor.AddTriggerCommand.Execute(null);
        editor.TriggerScripts[1].NameText = "启动";

        editor.SaveCommand.Execute(null);

        Assert.True(vm.IsPointScriptDialogOpen);
        Assert.Equal("流程名称不能重复", editor.StatusText);
        Assert.Null(plc.ExportConfig().Points[0].Script);
    }

    [Fact]
    public void 打开脚本弹框_加载禁用流程并保存()
    {
        using var vm = CreateVm();
        AddPlc(vm, "PLC-A", GetFreePort(), 1);
        var plc = vm.Plcs.Single();
        plc.ExportConfig().Points[0].Script = new SimulatedPointScriptConfig
        {
            TriggerScripts =
            [
                new SimulatedPointTriggerScriptConfig
                {
                    Name = "停用流程",
                    Enabled = false,
                    ValueText = "1",
                    Steps = [WriteStepConfig(plc, 0, "2")],
                },
            ],
        };

        vm.OpenPointScriptCommand.Execute(plc.Rows[0]);
        var trigger = vm.SelectedScriptPoint!.TriggerScripts.Single();
        Assert.Equal("停用流程", trigger.NameText);
        Assert.False(trigger.IsEnabled);

        vm.SelectedScriptPoint!.SaveCommand.Execute(null);

        var saved = plc.ExportConfig().Points[0].Script!.TriggerScripts.Single();
        Assert.Equal("停用流程", saved.Name);
        Assert.False(saved.Enabled);
    }

    [Fact]
    public void 同步流程步骤_支持上移调整顺序()
    {
        using var vm = CreateVm();
        AddPlc(vm, "PLC-A", GetFreePort(), 3);
        var plc = vm.Plcs.Single();
        plc.ExportConfig().Points[0].Script = new SimulatedPointScriptConfig
        {
            TriggerScripts =
            [
                new SimulatedPointTriggerScriptConfig
                {
                    ValueText = "1",
                    Steps =
                    [
                        WriteStepConfig(plc, 0, "10"),
                        WriteStepConfig(plc, 1, "11"),
                        WriteStepConfig(plc, 2, "12"),
                    ],
                },
            ],
        };

        vm.OpenPointScriptCommand.Execute(plc.Rows[0]);
        var trigger = vm.SelectedScriptPoint!.TriggerScripts.Single();
        trigger.Steps[1].MoveUpCommand.Execute(null);

        vm.SelectedScriptPoint!.SaveCommand.Execute(null);

        var steps = plc.ExportConfig().Points[0].Script!.TriggerScripts.Single().Steps;
        Assert.Equal([(ushort)1, (ushort)0, (ushort)2], steps.Select(step => step.TargetAddress).ToArray());
    }

    [Fact]
    public void 保存脚本弹框_非法表达式时保留弹框()
    {
        using var vm = CreateVm();
        AddPlc(vm, "PLC-A", GetFreePort(), 2);
        var plc = vm.Plcs.Single();
        vm.OpenPointScriptCommand.Execute(plc.Rows[0]);
        var editor = vm.SelectedScriptPoint!;
        editor.AddTriggerCommand.Execute(null);
        var trigger = editor.TriggerScripts.Single();
        trigger.Steps[0].SelectedTarget = FindTarget(editor, plc.Rows[1]);
        trigger.Steps[0].ValueExpression = "{value} *";

        editor.SaveCommand.Execute(null);

        Assert.True(vm.IsPointScriptDialogOpen);
        Assert.NotNull(editor.StatusText);
        Assert.Null(plc.ExportConfig().Points[0].Script);
    }

    [Fact]
    public void 打开脚本弹框_加载已保存流程步骤()
    {
        using var vm = CreateVm();
        AddPlc(vm, "PLC-A", GetFreePort(), 3);
        var plc = vm.Plcs.Single();
        plc.ExportConfig().Points[0].Script = new SimulatedPointScriptConfig
        {
            RandomChange = new SimulatorRandomChangeConfig
            {
                Enabled = true,
                IntervalMilliseconds = 2500,
                MinValueText = "3",
                MaxValueText = "8",
            },
            TriggerScripts =
            [
                new SimulatedPointTriggerScriptConfig
                {
                    ValueText = "1",
                    Steps =
                    [
                        new SimulatedPointStepConfig
                        {
                            StepType = SimulatorPointStepType.Write,
                            TargetUnitId = 1,
                            TargetFunctionCode = ModbusFunctionCode.ReadHoldingRegisters,
                            TargetDataType = RegisterDataType.UInt16,
                            TargetAddress = 1,
                            ValueExpression = "2",
                        },
                        new SimulatedPointStepConfig
                        {
                            StepType = SimulatorPointStepType.Delay,
                            DelayMilliseconds = 2000,
                        },
                    ],
                },
            ],
        };

        vm.OpenPointScriptCommand.Execute(plc.Rows[0]);
        var editor = vm.SelectedScriptPoint!;
        var trigger = editor.TriggerScripts.Single();

        Assert.True(editor.RandomEnabled);
        Assert.Equal("2500", editor.RandomIntervalText);
        Assert.Equal("3", editor.RandomMinText);
        Assert.Equal("8", editor.RandomMaxText);
        Assert.Equal(2, trigger.Steps.Count);
        Assert.Equal(0, trigger.Steps[0].StepTypeIndex);
        Assert.Equal((ushort)1, trigger.Steps[0].SelectedTarget!.Row.Address);
        Assert.Equal("2", trigger.Steps[0].ValueExpression);
        Assert.Equal(1, trigger.Steps[1].StepTypeIndex);
        Assert.Equal("2000", trigger.Steps[1].DelayText);
    }

    #endregion

    #region 测试辅助

    private PlcSimulatorViewModel CreateVm()
        => new(new NullDialogService(false), new PollerProject());

    private static void AddPlc(PlcSimulatorViewModel vm, string name, int port, int pointCount)
    {
        vm.NewPlcName = name;
        vm.NewPlcPort = port.ToString();
        vm.AddPlcCommand.Execute(null);
        vm.PointTargetPlc = vm.Plcs.Single(p => p.Name == name);
        vm.PointSlaveIdText = "1";
        vm.PointAreaIndex = 2;
        vm.PointDataType = RegisterDataType.UInt16;
        vm.PointStartText = "0";
        vm.PointCountText = pointCount.ToString();
        vm.AddPointsToPlcCommand.Execute(null);
    }

    private static SimulatedPointStepConfig WriteStepConfig(VirtualPlcViewModel plc, int pointIndex, string expression)
    {
        var target = plc.ExportConfig().Points[pointIndex];
        return new SimulatedPointStepConfig
        {
            StepType = SimulatorPointStepType.Write,
            TargetUnitId = target.UnitId,
            TargetFunctionCode = target.FunctionCode,
            TargetDataType = target.DataType,
            TargetAddress = target.Address,
            ValueExpression = expression,
        };
    }

    private static SimulatorWritePointViewModel FindTarget(PointScriptEditorViewModel editor, SimulatorRegisterRow row)
        => editor.TargetOptions.Single(option => option.Row == row);

    private static int GetFreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private sealed class NullDialogService(bool confirm) : IDialogService
    {
        private readonly bool _confirm = confirm;
        public Task<ConnectionDialogResult?> ShowConnectionDialogAsync(ConnectionDialogViewModel viewModel)
            => Task.FromResult<ConnectionDialogResult?>(null);

        public Task<bool> ShowConfirmAsync(string title, string message)
            => Task.FromResult(_confirm);
    }

    #endregion
}






