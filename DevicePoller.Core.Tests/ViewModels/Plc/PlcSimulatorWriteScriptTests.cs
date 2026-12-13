using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using DevicePoller.Localization;
using DevicePoller.Services;
using System.Net;
using System.Net.Sockets;
using Xunit;
using DevicePoller.Core.Tests.TestDoubles;
using DevicePoller.ViewModels.Plc;
using DevicePoller.Core.Modbus.Simulator;

namespace DevicePoller.Core.Tests.ViewModels.Plc;

public sealed class PlcSimulatorWriteScriptTests
{
    [Fact]
    public void 配置模型_包含一键写入脚本集合()
    {
        var config = new SimulatorConfig();

        Assert.NotNull(config.WriteScripts);
    }

    [Fact]
    public void 一键写入_跨PLC停止状态按步骤写入并导出()
    {
        using var vm = CreateVm();
        AddPlc(vm, "PLC-A", GetFreePort());
        AddPlc(vm, "PLC-B", GetFreePort());
        AddPoint(vm, "PLC-A", 2, RegisterDataType.Int16, "温度");
        AddPoint(vm, "PLC-B", 0, RegisterDataType.Bool, "启动");

        vm.NewWriteScriptName = "联锁写入";
        vm.AddWriteScriptCommand.Execute(null);
        var script = Assert.Single(vm.WriteScripts);

        var coilPoint = FindPoint(vm, "启动");
        var registerPoint = FindPoint(vm, "温度");
        vm.SelectedWritePoint = coilPoint;
        vm.AddWriteStepCommand.Execute(null);
        vm.SelectedWritePoint = registerPoint;
        vm.AddWriteStepCommand.Execute(null);
        ((SimulatorWriteStepViewModel)script.Steps[0]).ValueText = "1";
        ((SimulatorWriteStepViewModel)script.Steps[1]).ValueText = "123";

        script.ExecuteCommand.Execute(null);

        Assert.Null(vm.WriteScriptStatusText ?? null);
        var plcA = vm.Plcs.Single(p => p.Name == "PLC-A");
        var plcB = vm.Plcs.Single(p => p.Name == "PLC-B");
        Assert.Equal((ushort)123, plcA.ExportConfig().Slaves.Single().HoldingRegisterValues[0]);
        Assert.True(plcB.ExportConfig().Slaves.Single().CoilValues[0]);
        var exported = vm.ExportSimulatorConfig();
        var exportedScript = Assert.Single(exported.WriteScripts);
        Assert.Equal("联锁写入", exportedScript.Name);
        Assert.Equal(["1", "123"], exportedScript.Steps.Select(s => s.ValueText).ToArray());
    }

    [Fact]
    public void 一键写入_顺序调整后同点位最终值改变()
    {
        using var vm = CreateVm();
        AddPlc(vm, "PLC-A", GetFreePort());
        AddPoint(vm, "PLC-A", 2, RegisterDataType.UInt16, "产量");
        vm.NewWriteScriptName = "顺序";
        vm.AddWriteScriptCommand.Execute(null);
        var script = Assert.Single(vm.WriteScripts);
        vm.SelectedWritePoint = FindPoint(vm, "产量");
        vm.AddWriteStepCommand.Execute(null);
        vm.AddWriteStepCommand.Execute(null);
        ((SimulatorWriteStepViewModel)script.Steps[0]).ValueText = "10";
        ((SimulatorWriteStepViewModel)script.Steps[1]).ValueText = "20";

        script.ExecuteCommand.Execute(null);
        Assert.Equal((ushort)20, vm.Plcs.Single().ExportConfig().Slaves.Single().HoldingRegisterValues[0]);

        script.Steps[1].MoveUpCommand.Execute(null);
        Assert.Equal([1, 2], script.Steps.Select(s => s.Sequence).ToArray());
        Assert.Equal(["20", "10"], vm.ExportSimulatorConfig().WriteScripts.Single().Steps.Select(s => s.ValueText).ToArray());
        script.ExecuteCommand.Execute(null);

        Assert.Equal((ushort)10, vm.Plcs.Single().ExportConfig().Slaves.Single().HoldingRegisterValues[0]);
    }

    [Fact]
    public void 步骤删除后不再导出()
    {
        using var vm = CreateVm();
        AddPlc(vm, "PLC-A", GetFreePort());
        AddPoint(vm, "PLC-A", 2, RegisterDataType.UInt16, "产量");
        vm.NewWriteScriptName = "删除步骤";
        vm.AddWriteScriptCommand.Execute(null);
        var script = Assert.Single(vm.WriteScripts);
        vm.SelectedWritePoint = FindPoint(vm, "产量");
        vm.AddWriteStepCommand.Execute(null);
        vm.AddWriteStepCommand.Execute(null);

        script.Steps[0].RemoveCommand.Execute(null);

        Assert.Single(script.Steps);
        Assert.Single(vm.ExportSimulatorConfig().WriteScripts.Single().Steps);
    }
    [Fact]
    public void 添加点位_使用同步输入值并保存到步骤()
    {
        using var vm = CreateVm();
        AddPlc(vm, "PLC-A", GetFreePort());
        AddPoint(vm, "PLC-A", 2, RegisterDataType.Float32, "温度");
        vm.NewWriteScriptName = "输入值";
        vm.AddWriteScriptCommand.Execute(null);
        vm.SelectedWritePoint = FindPoint(vm, "温度");
        vm.NewWriteStepValueText = "1.25";

        vm.AddWriteStepCommand.Execute(null);

        Assert.Null(vm.WriteScriptStatusText ?? null);
        Assert.Equal("1.25", ((SimulatorWriteStepViewModel)Assert.Single(vm.WriteScripts).Steps.Single()).ValueText);
    }

    [Fact]
    public void 添加点位_Bool输入非法时不生成步骤()
    {
        using var vm = CreateVm();
        AddPlc(vm, "PLC-A", GetFreePort());
        AddPoint(vm, "PLC-A", 0, RegisterDataType.Bool, "启动");
        vm.NewWriteScriptName = "布尔输入";
        vm.AddWriteScriptCommand.Execute(null);
        vm.SelectedWritePoint = FindPoint(vm, "启动");
        vm.NewWriteStepValueText = "2";

        vm.AddWriteStepCommand.Execute(null);

        Assert.Empty(Assert.Single(vm.WriteScripts).Steps);
        Assert.Equal(LangStrings.Get("Sim_ScriptNewValueInvalid"), vm.WriteScriptStatusText);
    }

    [Fact]
    public void 添加点位_数值输入非法时不生成步骤()
    {
        using var vm = CreateVm();
        AddPlc(vm, "PLC-A", GetFreePort());
        AddPoint(vm, "PLC-A", 2, RegisterDataType.Int16, "温度");
        vm.NewWriteScriptName = "数值输入";
        vm.AddWriteScriptCommand.Execute(null);
        vm.SelectedWritePoint = FindPoint(vm, "温度");
        vm.NewWriteStepValueText = "abc";

        vm.AddWriteStepCommand.Execute(null);

        Assert.Empty(Assert.Single(vm.WriteScripts).Steps);
        Assert.Equal(LangStrings.Get("Sim_ScriptNewValueInvalid"), vm.WriteScriptStatusText);
    }

    [Fact]
    public void 文案_删除脚本按钮使用独立键()
    {
        Assert.Equal("删除脚本", LangStrings.Get("Sim_DeleteScript"));
    }
    [Fact]
    public void 点位选项_点位名称显示在最前()
    {
        using var vm = CreateVm();
        AddPlc(vm, "PLC-A", GetFreePort());
        AddPoint(vm, "PLC-A", 2, RegisterDataType.Float32, "温度");

        var option = FindPoint(vm, "温度");

        Assert.StartsWith("温度", option.Display, StringComparison.Ordinal);
        Assert.Contains("PLC-A", option.Display, StringComparison.Ordinal);
    }

    [Fact]
    public void 一键写入_Bool文本支持01和TrueFalse()
    {
        using var vm = CreateVm();
        AddPlc(vm, "PLC-A", GetFreePort());
        AddPoint(vm, "PLC-A", 0, RegisterDataType.Bool, "启动");
        vm.NewWriteScriptName = "布尔";
        vm.AddWriteScriptCommand.Execute(null);
        var script = Assert.Single(vm.WriteScripts);
        vm.SelectedWritePoint = FindPoint(vm, "启动");
        vm.AddWriteStepCommand.Execute(null);

        ((SimulatorWriteStepViewModel)script.Steps[0]).ValueText = "0";
        script.ExecuteCommand.Execute(null);
        Assert.False(vm.Plcs.Single().ExportConfig().Slaves.Single().CoilValues[0]);

        ((SimulatorWriteStepViewModel)script.Steps[0]).ValueText = "False";
        script.ExecuteCommand.Execute(null);
        Assert.False(vm.Plcs.Single().ExportConfig().Slaves.Single().CoilValues[0]);

        ((SimulatorWriteStepViewModel)script.Steps[0]).ValueText = "1";
        script.ExecuteCommand.Execute(null);
        Assert.True(vm.Plcs.Single().ExportConfig().Slaves.Single().CoilValues[0]);

        ((SimulatorWriteStepViewModel)script.Steps[0]).ValueText = "TRUE";
        script.ExecuteCommand.Execute(null);
        Assert.True(vm.Plcs.Single().ExportConfig().Slaves.Single().CoilValues[0]);
    }

    [Fact]
    public void 删除虚拟PLC后脚本点位标记缺失()
    {
        var vm = CreateVm(confirm: true);
        AddPlc(vm, "PLC-A", GetFreePort());
        AddPoint(vm, "PLC-A", 2, RegisterDataType.Int16, "温度");
        vm.NewWriteScriptName = "跨PLC";
        vm.AddWriteScriptCommand.Execute(null);
        var script = Assert.Single(vm.WriteScripts);
        vm.SelectedWritePoint = FindPoint(vm, "温度");
        vm.AddWriteStepCommand.Execute(null);

        vm.RemovePlcCommand.Execute(vm.Plcs.Single());

        Assert.True(script.Steps[0].IsPointMissing);
    }
    [Fact]
    public void 一键写入_非法值整体校验不产生部分写入()
    {
        using var vm = CreateVm();
        AddPlc(vm, "PLC-A", GetFreePort());
        AddPlc(vm, "PLC-B", GetFreePort());
        AddPoint(vm, "PLC-A", 2, RegisterDataType.Int16, "温度");
        AddPoint(vm, "PLC-B", 0, RegisterDataType.Bool, "启动");
        vm.NewWriteScriptName = "校验";
        vm.AddWriteScriptCommand.Execute(null);
        var script = Assert.Single(vm.WriteScripts);
        vm.SelectedWritePoint = FindPoint(vm, "温度");
        vm.AddWriteStepCommand.Execute(null);
        vm.SelectedWritePoint = FindPoint(vm, "启动");
        vm.AddWriteStepCommand.Execute(null);
        ((SimulatorWriteStepViewModel)script.Steps[0]).ValueText = "100";
        ((SimulatorWriteStepViewModel)script.Steps[1]).ValueText = "2";

        script.ExecuteCommand.Execute(null);

        Assert.Equal(LangStrings.Format("Sim_ScriptStepValueInvalid", 2), vm.WriteScriptStatusText);
        Assert.Empty(vm.Plcs.Single(p => p.Name == "PLC-A").ExportConfig().Slaves.Single().HoldingRegisterValues);
        Assert.Empty(vm.Plcs.Single(p => p.Name == "PLC-B").ExportConfig().Slaves.Single().CoilValues);
    }

    [Fact]
    public void 一键写入_点位失效时标记缺失并阻断执行()
    {
        using var vm = CreateVm();
        AddPlc(vm, "PLC-A", GetFreePort());
        AddPoint(vm, "PLC-A", 2, RegisterDataType.Int16, "温度");
        vm.NewWriteScriptName = "失效";
        vm.AddWriteScriptCommand.Execute(null);
        var script = Assert.Single(vm.WriteScripts);
        vm.SelectedWritePoint = FindPoint(vm, "温度");
        vm.AddWriteStepCommand.Execute(null);
        ((SimulatorWriteStepViewModel)script.Steps[0]).ValueText = "88";
        var row = vm.Plcs.Single().Rows.Single();
        row.ValueText = "88";
        row.RemoveCommand.Execute(null);

        Assert.True(script.Steps[0].IsPointMissing);

        script.ExecuteCommand.Execute(null);

        Assert.Equal(LangStrings.Format("Sim_ScriptPointMissing", 1), vm.WriteScriptStatusText);
        Assert.Equal((ushort)88, vm.Plcs.Single().ExportConfig().Slaves.Single().HoldingRegisterValues[0]);
    }

    [Fact]
    public async Task 一键写入_运行状态写入缓冲并显示类型解码值()
    {
        using var vm = CreateVm();
        AddPlc(vm, "PLC-A", GetFreePort(), RegisterWordOrder.CDAB);
        AddPoint(vm, "PLC-A", 2, RegisterDataType.Float32, "温度");
        var plc = vm.Plcs.Single();
        await plc.StartCommand.ExecuteAsync(null);
        vm.NewWriteScriptName = "运行";
        vm.AddWriteScriptCommand.Execute(null);
        var script = Assert.Single(vm.WriteScripts);
        vm.SelectedWritePoint = FindPoint(vm, "温度");
        vm.AddWriteStepCommand.Execute(null);
        ((SimulatorWriteStepViewModel)script.Steps[0]).ValueText = "1.25";

        script.ExecuteCommand.Execute(null);

        var slave = plc.ExportConfig().Slaves.Single();
        var expectedWords = SimulatorTypedValue.Encode("1.25", RegisterWordOrder.CDAB, RegisterDataType.Float32);
        Assert.Equal<ushort[]>(expectedWords, [slave.HoldingRegisterValues[0], slave.HoldingRegisterValues[1]]);
        Assert.Equal("1.25", plc.Rows.Single().ValueText);
    }

    [Fact]
    public void Script_HasSteps_跟随步骤集合变化()
    {
        using var vm = CreateVm();
        AddPlc(vm, "PLC-A", GetFreePort());
        AddPoint(vm, "PLC-A", 2, RegisterDataType.Int16, "温度");
        vm.NewWriteScriptName = "启动";
        vm.AddWriteScriptCommand.Execute(null);
        var script = Assert.Single(vm.WriteScripts);
        Assert.False(script.HasSteps);
        vm.SelectedWritePoint = FindPoint(vm, "温度");
        vm.NewWriteStepValueText = "88";
        vm.AddWriteStepCommand.Execute(null);
        Assert.True(script.HasSteps);

        script.Steps[0].RemoveCommand.Execute(null);
        Assert.False(script.HasSteps);
    }

    private static PlcSimulatorViewModel CreateVm(bool confirm = false)
        => new(new NullDialogService(confirm), new PollerProject());

    private static void AddPlc(PlcSimulatorViewModel vm, string name, int port, RegisterWordOrder wordOrder = RegisterWordOrder.ABCD)
    {
        vm.NewPlcName = name;
        vm.NewPlcPort = port.ToString();
        vm.NewPlcWordOrder = wordOrder;
        vm.AddPlcCommand.Execute(null);
    }

    private static void AddPoint(PlcSimulatorViewModel vm, string plcName, int areaIndex, RegisterDataType dataType, string name)
    {
        vm.PointTargetPlc = vm.Plcs.Single(p => p.Name == plcName);
        vm.PointSlaveIdText = "1";
        vm.PointAreaIndex = areaIndex;
        vm.PointDataType = dataType;
        vm.PointStartText = "0";
        vm.PointCountText = "1";
        vm.PointNameText = name;
        vm.AddPointsToPlcCommand.Execute(null);
    }

    private static SimulatorWritePointViewModel FindPoint(PlcSimulatorViewModel vm, string pointName)
        => vm.WritePointOptions.Single(p => p.Row.PointName == pointName);

    private static int GetFreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }
}
