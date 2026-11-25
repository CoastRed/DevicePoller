using System.Net;
using System.Net.Sockets;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using DevicePoller.Services;
using DevicePoller.ViewModels;
using Xunit;

namespace DevicePoller.Core.Tests.ViewModels;

public sealed class PlcSimulatorPointScriptRuntimeTests : IDisposable
{
    #region 字段与生命周期

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"DevicePollerPointScriptRuntime_{Guid.NewGuid():N}.json");

    public void Dispose()
    {
        if (File.Exists(_path))
        {
            File.Delete(_path);
        }
    }

    #endregion

    #region 运行行为

    [Fact]
    public async Task 点位写入_同步流程立即执行首个写入步骤()
    {
        using var vm = CreateVm();
        var plc = AddPlcWithPoints(vm);
        plc.ExportConfig().Points[0].Script = Script(
            Trigger("1", WriteStep(plc, 0, "{value} * 2")));
        await plc.StartCommand.ExecuteAsync(null);
        plc.ScriptNow = DateTimeOffset.MinValue;

        plc.Rows[0].ValueText = "1";

        Assert.Equal("2", plc.Rows[0].ValueText);
        Assert.Equal((ushort)2, plc.ExportConfig().Slaves.Single().HoldingRegisterValues[0]);
    }

    [Fact]
    public async Task 点位写入_同步流程按延迟顺序执行()
    {
        using var vm = CreateVm();
        var plc = AddPlcWithPoints(vm);
        plc.ExportConfig().Points[0].Script = Script(
            Trigger("1",
                WriteStep(plc, 1, "2"),
                DelayStep(2000),
                WriteStep(plc, 2, "5")));
        await plc.StartCommand.ExecuteAsync(null);
        plc.ScriptNow = TestTime;
        plc.TickPointScripts(TestTime);

        plc.Rows[0].ValueText = "1";

        Assert.Equal("2", plc.Rows[1].ValueText);
        Assert.Equal("0", plc.Rows[2].ValueText);

        plc.TickPointScripts(TestTime.AddMilliseconds(1999));
        Assert.Equal("2", plc.Rows[1].ValueText);
        Assert.Equal("0", plc.Rows[2].ValueText);

        plc.TickPointScripts(TestTime.AddMilliseconds(2000));
        Assert.Equal("2", plc.Rows[1].ValueText);
        Assert.Equal("5", plc.Rows[2].ValueText);
    }

    [Fact]
    public async Task 点位写入_同步流程计算固定使用触发值()
    {
        using var vm = CreateVm();
        var plc = AddPlcWithPoints(vm);
        plc.ExportConfig().Points[0].Script = Script(
            Trigger("1",
                WriteStep(plc, 1, "2"),
                DelayStep(2000),
                WriteStep(plc, 2, "{value} * 5")));
        await plc.StartCommand.ExecuteAsync(null);
        plc.ScriptNow = TestTime;
        plc.TickPointScripts(TestTime);

        plc.Rows[0].ValueText = "1";
        plc.Rows[0].ValueText = "7";
        plc.TickPointScripts(TestTime.AddMilliseconds(2000));

        Assert.Equal("2", plc.Rows[1].ValueText);
        Assert.Equal("5", plc.Rows[2].ValueText);
    }

    [Fact]
    public async Task 虚拟PLC停止_取消未完成同步流程()
    {
        using var vm = CreateVm();
        var plc = AddPlcWithPoints(vm);
        plc.ExportConfig().Points[0].Script = Script(
            Trigger("1",
                WriteStep(plc, 1, "2"),
                DelayStep(2000),
                WriteStep(plc, 2, "5")));
        await plc.StartCommand.ExecuteAsync(null);
        plc.ScriptNow = TestTime;
        plc.TickPointScripts(TestTime);
        plc.Rows[0].ValueText = "1";

        await plc.StopCommand.ExecuteAsync(null);
        plc.TickPointScripts(TestTime.AddMilliseconds(2000));

        Assert.Equal("2", plc.Rows[1].ValueText);
        Assert.Equal("0", plc.Rows[2].ValueText);
    }

    #endregion

    #region 测试辅助

    private static readonly DateTimeOffset TestTime = new(2026, 11, 24, 10, 0, 0, TimeSpan.Zero);

    private PlcSimulatorViewModel CreateVm()
        => new(new NullDialogService(false), new PollerProject());

    private VirtualPlcViewModel AddPlcWithPoints(PlcSimulatorViewModel vm)
    {
        vm.NewPlcName = "PLC-A";
        vm.NewPlcPort = GetFreePort().ToString();
        vm.AddPlcCommand.Execute(null);
        var plc = vm.Plcs.Single();
        vm.PointTargetPlc = plc;
        vm.PointSlaveIdText = "1";
        vm.PointAreaIndex = 2;
        vm.PointDataType = RegisterDataType.UInt16;
        vm.PointStartText = "0";
        vm.PointCountText = "3";
        vm.AddPointsToPlcCommand.Execute(null);
        return plc;
    }

    private static SimulatedPointScriptConfig Script(params SimulatedPointTriggerScriptConfig[] triggers)
        => new() { TriggerScripts = [.. triggers] };

    private static SimulatedPointTriggerScriptConfig Trigger(string value, params SimulatedPointStepConfig[] steps)
        => new() { ValueText = value, Steps = [.. steps] };

    private static SimulatedPointStepConfig WriteStep(VirtualPlcViewModel plc, int pointIndex, string expression)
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

    private static SimulatedPointStepConfig DelayStep(int milliseconds)
        => new()
        {
            StepType = SimulatorPointStepType.Delay,
            DelayMilliseconds = milliseconds,
        };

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
