using CommunityToolkit.Mvvm.Input;
using System.Runtime.CompilerServices;
using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Client;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using DevicePoller.Localization;
using DevicePoller.Services;
using DevicePoller.Core.Tests.TestDoubles;
using Xunit;
using DevicePoller.ViewModels.Dialogs;
using DevicePoller.ViewModels.Plc;

namespace DevicePoller.Core.Tests.ViewModels.Plc;

public sealed class PlcMonitorViewModelTests
{
    [Fact]
    public void 点位名称搜索_只保留匹配点位()
    {
        var viewModel = CreateViewModel("Temperature", "Pressure");

        viewModel.PointSearchText = "temp";

        var group = Assert.Single(viewModel.FilteredGroups);
        var row = Assert.Single(group.VisiblePoints);
        Assert.Equal("Temperature", row.Name);
    }

    [Fact]
    public void 清除点位搜索_恢复全部点位显示()
    {
        var viewModel = CreateViewModel("Temperature", "Pressure");
        viewModel.PointSearchText = "temp";

        viewModel.ClearPointSearchCommand.Execute(null);

        Assert.Equal(string.Empty, viewModel.PointSearchText);
        Assert.False(viewModel.HasPointSearchText);
        Assert.Equal(2, Assert.Single(viewModel.FilteredGroups).VisiblePoints.Count);
    }

    [Fact]
    public void 点位名称为空时表格保持空显示()
    {
        var viewModel = CreateViewModel(string.Empty, "Temperature");

        var rows = Assert.Single(viewModel.FilteredGroups).Points;
        Assert.Equal(string.Empty, rows[0].Name);
        Assert.Equal("Temperature", rows[1].Name);
    }

    [Fact]
    public void 点位名称修改后触发保存并按新名称过滤()
    {
        var saveCount = 0;
        var group = new MonitorGroupViewModel(new StubProtocolClientFactory(), "PLC-A", () => saveCount++);
        group.TryAddPoint(1, "Temperature", ModbusFunctionCode.ReadHoldingRegisters, 0, RegisterDataType.Int16);
        var row = Assert.Single(group.Points);

        row.Name = "Pressure";

        Assert.Equal("Pressure", row.Name);
        Assert.Equal(1, saveCount);
        group.SetPointNameFilter("press");
        Assert.Equal(row, Assert.Single(group.VisiblePoints));
    }

    [Fact]
    public void 点位初始值保持空显示()
    {
        var row = new MonitorPointRow("PLC-A", 1, "Temperature", ModbusFunctionCode.ReadHoldingRegisters, 0, RegisterDataType.Int16);

        Assert.Equal(string.Empty, row.Value);
    }

    [Fact]
    public void 点位读取成功后清除失败状态()
    {
        var row = new MonitorPointRow("PLC-A", 1, "Temperature", ModbusFunctionCode.ReadHoldingRegisters, 0, RegisterDataType.Int16);
        row.MarkReadFailed();

        row.Update("123");

        Assert.Equal("123", row.Value);
        Assert.False(row.IsValueFailed);
    }

    [Fact]
    public void 点位读取失败后显示红色失败文本()
    {
        var row = new MonitorPointRow("PLC-A", 1, "Temperature", ModbusFunctionCode.ReadHoldingRegisters, 0, RegisterDataType.Int16);
        row.Update("123");

        row.MarkReadFailed();

        Assert.Equal(DevicePoller.Localization.LangStrings.Get("Mon_ReadFailed"), row.Value);
        Assert.True(row.IsValueFailed);
    }

    [Fact]
    public async Task 写入结果未知_分组状态提示读回确认()
    {
        var factory = new SingleStubProtocolClientFactory();
        factory.Client.FailWriteTimes = 1;
        factory.Client.WriteException = new WriteOutcomeUnknownException(new TimeoutException());
        var group = new MonitorGroupViewModel(factory, "PLC-A", () => { }, () => new ModbusConnectionSettings());
        group.TryAddPoint(1, "阀门", ModbusFunctionCode.ReadHoldingRegisters, 0, RegisterDataType.Int16);

        await group.WritePointCommand.ExecuteAsync(Assert.Single(group.Points));

        Assert.Contains("读回确认", group.LastWriteStatusText);
    }

    [Fact]
    public async Task 写入结果_显示在分组级状态中()
    {
        var group = new MonitorGroupViewModel(new StubProtocolClientFactory(), "PLC-A", () => { });
        group.TryAddPoint(1, "Temperature", ModbusFunctionCode.ReadHoldingRegisters, 0, RegisterDataType.Int16);
        var row = Assert.Single(group.Points);

        await group.WritePointCommand.ExecuteAsync(row);

        Assert.StartsWith("Temperature", group.LastWriteStatusText, StringComparison.Ordinal);
        Assert.Contains(DevicePoller.Localization.LangStrings.Get("Mon_WriteNotConnected"), group.LastWriteStatusText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task 写入成功结果_包含点位名称和写入值()
    {
        var factory = new SingleStubProtocolClientFactory();
        var group = new MonitorGroupViewModel(factory, "PLC-A", () => { });
        group.TryAddPoint(1, "Temperature", ModbusFunctionCode.ReadCoils, 0, RegisterDataType.Bool);
        var row = Assert.Single(group.Points);
        await group.StartAsync(new ModbusConnectionSettings { Transport = ModbusTransport.Tcp }, 50);

        try
        {
            await group.WriteCoilTrueCommand.ExecuteAsync(row);
        }
        finally
        {
            await group.StopAsync();
        }

        var expected = DevicePoller.Localization.LangStrings.Format(
            "Status_WritePointResult",
            "Temperature",
            DevicePoller.Localization.LangStrings.Format("Status_WriteValueSuccess", "True"));
        Assert.Equal(expected, group.LastWriteStatusText);
    }

    [Fact]
    public async Task 写入成功结果_点位名称为空时回退使用地址()
    {
        var factory = new SingleStubProtocolClientFactory();
        var group = new MonitorGroupViewModel(factory, "PLC-A", () => { });
        group.TryAddPoint(1, string.Empty, ModbusFunctionCode.ReadCoils, 12, RegisterDataType.Bool);
        var row = Assert.Single(group.Points);
        await group.StartAsync(new ModbusConnectionSettings { Transport = ModbusTransport.Tcp }, 50);

        try
        {
            await group.WriteCoilTrueCommand.ExecuteAsync(row);
        }
        finally
        {
            await group.StopAsync();
        }

        var expected = DevicePoller.Localization.LangStrings.Format(
            "Status_WritePointResult",
            "12",
            DevicePoller.Localization.LangStrings.Format("Status_WriteValueSuccess", "True"));
        Assert.Equal(expected, group.LastWriteStatusText);
    }

    [Fact]
    public void 标签文本_默认只显示用户标签()
    {
        var named = new MonitorPointRow("PLC-A", 1, "Temperature", ModbusFunctionCode.ReadCoils, 0, RegisterDataType.Bool, ["现场", "告警"]);
        var empty = new MonitorPointRow("PLC-A", 1, string.Empty, ModbusFunctionCode.ReadCoils, 0, RegisterDataType.Bool);

        Assert.Equal("现场,告警", named.TagsText);
        Assert.Equal(string.Empty, empty.TagsText);
    }

    [Fact]
    public async Task 临时写入_未启动监控时自动连接写入并关闭()
    {
        var factory = new SingleStubProtocolClientFactory();
        var group = new MonitorGroupViewModel(factory, "PLC-A", () => { }, () => new ModbusConnectionSettings { Transport = ModbusTransport.Tcp });
        group.TryAddPoint(1, "Temperature", ModbusFunctionCode.ReadCoils, 8, RegisterDataType.Bool);
        var row = Assert.Single(group.Points);

        await group.WriteCoilTrueCommand.ExecuteAsync(row);

        var expected = DevicePoller.Localization.LangStrings.Format(
            "Status_WritePointResult", "Temperature",
            DevicePoller.Localization.LangStrings.Format("Status_WriteValueSuccess", "True"));
        Assert.Equal(expected, group.LastWriteStatusText);
        Assert.Equal(1, factory.Client.ConnectCount);
        Assert.Equal(1, factory.Client.DisconnectCount);
        Assert.Equal(1, factory.Client.DisposeCount);
        Assert.False(factory.Client.IsConnected);
    }

    [Theory]
    [InlineData("WriteRegisterOneCommand", 1)]
    [InlineData("WriteRegisterZeroCommand", 0)]
    public async Task 寄存器快捷写入_未启动监控时临时连接写入指定值(string commandName, ushort expectedValue)
    {
        var factory = new SingleStubProtocolClientFactory();
        var group = new MonitorGroupViewModel(factory, "PLC-A", () => { }, () => new ModbusConnectionSettings { Transport = ModbusTransport.Tcp });
        group.TryAddPoint(1, "Register", ModbusFunctionCode.ReadHoldingRegisters, 20, RegisterDataType.Int16);
        var row = Assert.Single(group.Points);
        var command = Assert.IsAssignableFrom<IAsyncRelayCommand<MonitorPointRow?>>(typeof(MonitorGroupViewModel).GetProperty(commandName)!.GetValue(group));

        await command.ExecuteAsync(row);

        Assert.Equal(20, factory.Client.LastSingleWrite.Start);
        Assert.Equal(expectedValue, factory.Client.LastSingleWrite.Value);
        Assert.Equal(1, factory.Client.ConnectCount);
        Assert.Equal(1, factory.Client.DisposeCount);
        Assert.False(factory.Client.IsConnected);
    }

    [Fact]
    public async Task 读取一次_未启动监控时临时连接读取并更新值()
    {
        var factory = new SingleStubProtocolClientFactory();
        var group = new MonitorGroupViewModel(factory, "PLC-A", () => { }, () => new ModbusConnectionSettings { Transport = ModbusTransport.Tcp });
        group.TryAddPoint(1, "Temperature", ModbusFunctionCode.ReadHoldingRegisters, 10, RegisterDataType.Int16);
        var row = Assert.Single(group.Points);
        Assert.Equal(group.ReadPointOnceCommand, row.ReadOnceCommand);
        factory.Client.HoldingRegisterResults.Enqueue([123]);

        await group.ReadPointOnceCommand.ExecuteAsync(row);

        Assert.Equal("123", row.Value);
        Assert.False(row.IsValueFailed);
        Assert.Equal(1, factory.Client.ConnectCount);
        Assert.Equal(1, factory.Client.DisconnectCount);
        Assert.Equal(1, factory.Client.DisposeCount);
        Assert.False(factory.Client.IsConnected);
    }

    [Fact]
    public async Task 读取一次_开始监控后命令不可执行()
    {
        var factory = new SingleStubProtocolClientFactory();
        var group = new MonitorGroupViewModel(factory, "PLC-A", () => { }, () => new ModbusConnectionSettings { Transport = ModbusTransport.Tcp });
        group.TryAddPoint(1, "Temperature", ModbusFunctionCode.ReadHoldingRegisters, 10, RegisterDataType.Int16);
        var row = Assert.Single(group.Points);
        await group.StartAsync(new ModbusConnectionSettings { Transport = ModbusTransport.Tcp }, 50);

        try
        {
            Assert.False(group.ReadPointOnceCommand.CanExecute(row));
            Assert.Equal(0, factory.Client.TotalOperations);
        }
        finally
        {
            await group.StopAsync();
        }
    }

    [Fact]
    public void 脚本新建_空名称被拒绝()
    {
        var viewModel = CreateViewModel("Temperature");
        viewModel.NewWriteScriptName = "   ";

        viewModel.AddWriteScriptCommand.Execute(null);

        Assert.Empty(viewModel.WriteScripts);
        Assert.Equal(DevicePoller.Localization.LangStrings.Get("Mon_ScriptNameRequired"), viewModel.WriteScriptStatusText);
    }

    [Fact]
    public void 脚本新建_重名被拒绝()
    {
        var viewModel = CreateViewModel("Temperature");
        viewModel.NewWriteScriptName = "联锁";
        viewModel.AddWriteScriptCommand.Execute(null);
        viewModel.NewWriteScriptName = "联锁";

        viewModel.AddWriteScriptCommand.Execute(null);

        Assert.Single(viewModel.WriteScripts);
        Assert.Equal(DevicePoller.Localization.LangStrings.Get("Mon_ScriptNameExists"), viewModel.WriteScriptStatusText);
    }

    [Fact]
    public async Task 脚本删除_确认后移除并更新选中态()
    {
        var dialog = new NullDialogService(true);
        var viewModel = CreateViewModel(CreateProject(new MonitorPointConfig { Name = "Temperature" }), dialogService: dialog);
        var script = CreateScriptWithStep(viewModel, "联锁", "Temperature", "1");

        await viewModel.RemoveWriteScriptCommand.ExecuteAsync(script);

        Assert.Empty(viewModel.WriteScripts);
        Assert.Null(viewModel.SelectedWriteScript);
        Assert.Equal(DevicePoller.Localization.LangStrings.Get("Mon_ScriptRemoved"), viewModel.WriteScriptStatusText);
    }

    [Fact]
    public void 脚本添加步骤_合法值按点位坐标记录()
    {
        var viewModel = CreateViewModel("Temperature");
        viewModel.NewWriteScriptName = "联锁";
        viewModel.AddWriteScriptCommand.Execute(null);
        var script = Assert.Single(viewModel.WriteScripts);
        viewModel.RefreshWritePointOptions();
        viewModel.SelectedWritePoint = Assert.Single(viewModel.WritePointOptions);
        viewModel.NewWriteStepValueText = "123";

        viewModel.AddWriteStepCommand.Execute(null);

        var step = Assert.Single(script.Steps);
        Assert.Equal(1, step.Sequence);
        var config = Assert.Single(viewModel.ExportMonitorWriteScripts().Single().Steps);
        Assert.Equal("PLC-A", config.ConnectionName);
        Assert.Equal((byte)1, config.SlaveId);
        Assert.Equal(ModbusFunctionCode.ReadHoldingRegisters, config.FunctionCode);
        Assert.Equal(RegisterDataType.Int16, config.DataType);
        Assert.Equal((ushort)0, config.Address);
        Assert.Equal("123", config.ValueText);
    }

    [Fact]
    public void 脚本添加步骤_值非法被拒绝()
    {
        var viewModel = CreateViewModel("Temperature");
        var script = CreateScriptWithStep(viewModel, "联锁", "Temperature", "123");
        viewModel.NewWriteStepValueText = "abc";

        viewModel.AddWriteStepCommand.Execute(null);

        Assert.Single(script.Steps);
        Assert.Equal(DevicePoller.Localization.LangStrings.Get("Mon_ScriptNewValueInvalid"), viewModel.WriteScriptStatusText);
    }

    [Fact]
    public void 脚本步骤_上移改变执行顺序与导出顺序()
    {
        var viewModel = CreateViewModel("A点", "B点");
        viewModel.RefreshWritePointOptions();
        var script = CreateScriptWithStep(viewModel, "顺序", "A点", "1");
        viewModel.SelectedWritePoint = viewModel.WritePointOptions.Single(p => p.PointName == "B点");
        viewModel.NewWriteStepValueText = "2";
        viewModel.AddWriteStepCommand.Execute(null);

        script.Steps[1].MoveUpCommand.Execute(null);

        Assert.Equal(1, script.Steps[0].Sequence);
        Assert.Equal(2, script.Steps[1].Sequence);
        Assert.False(script.Steps[0].CanMoveUp);
        Assert.Equal(["2", "1"], viewModel.ExportMonitorWriteScripts().Single().Steps.Select(s => s.ValueText).ToArray());
    }

    [Fact]
    public async Task 脚本执行_未监控分组走临时连接按步骤写入并断开()
    {
        var factory = new SingleStubProtocolClientFactory();
        var viewModel = CreateViewModel(CreateProject(new MonitorPointConfig { Name = "Temperature" }), factory, new NullDialogService(confirm: true));
        var script = CreateScriptWithStep(viewModel, "联锁", "Temperature", "123");

        await script.ExecuteCommand.ExecuteAsync(null);

        Assert.Equal(DevicePoller.Localization.LangStrings.Format("Mon_ScriptExecuted", "联锁", 1), viewModel.WriteScriptStatusText);
        Assert.Equal((ushort)0, factory.Client.LastSingleWrite.Start);
        Assert.Equal((ushort)123, factory.Client.LastSingleWrite.Value);
        Assert.Equal(1, factory.Client.ConnectCount);
        Assert.Equal(1, factory.Client.DisconnectCount);
        Assert.Equal(1, factory.Client.DisposeCount);
        Assert.False(factory.Client.IsConnected);
    }

    [Fact]
    public async Task 脚本执行_确认框列出脚本连接与步数_取消则不写入()
    {
        var factory = new SingleStubProtocolClientFactory();
        var dialog = new NullDialogService(confirm: false);
        var viewModel = CreateViewModel(CreateProject(new MonitorPointConfig { Name = "Temperature" }), factory, dialog);
        var script = CreateScriptWithStep(viewModel, "联锁", "Temperature", "123");

        await script.ExecuteCommand.ExecuteAsync(null);

        Assert.Equal(LangStrings.Format("Mon_RunScriptMessage", "联锁", "PLC-A", 1), dialog.LastConfirmMessage);
        Assert.Equal(0, factory.Client.ConnectCount);
        Assert.Equal(0, factory.Client.TotalOperations);
    }

    [Fact]
    public async Task 脚本执行_线圈点位按布尔值写入()
    {
        var factory = new SingleStubProtocolClientFactory();
        var project = CreateProject(new MonitorPointConfig
        {
            Name = "启动",
            FunctionCode = ModbusFunctionCode.ReadCoils,
            Address = 5,
            DataType = RegisterDataType.Bool,
        });
        var viewModel = CreateViewModel(project, factory, new NullDialogService(confirm: true));
        var script = CreateScriptWithStep(viewModel, "联锁", "启动", "1");

        await script.ExecuteCommand.ExecuteAsync(null);

        Assert.Equal((ushort)5, factory.Client.LastSingleCoilWrite.Start);
        Assert.True(factory.Client.LastSingleCoilWrite.Value);
        Assert.Equal(DevicePoller.Localization.LangStrings.Format("Mon_ScriptExecuted", "联锁", 1), viewModel.WriteScriptStatusText);
    }

    [Fact]
    public async Task 脚本执行_监控中走活动连接()
    {
        var factory = new SingleStubProtocolClientFactory();
        var viewModel = CreateViewModel(CreateProject(new MonitorPointConfig { Name = "Temperature" }), factory, new NullDialogService(confirm: true));
        var script = CreateScriptWithStep(viewModel, "联锁", "Temperature", "123");
        var group = Assert.Single(viewModel.Groups);
        await group.StartAsync(new ModbusConnectionSettings { Transport = ModbusTransport.Tcp }, 50);

        try
        {
            await script.ExecuteCommand.ExecuteAsync(null);

            Assert.Equal(DevicePoller.Localization.LangStrings.Format("Mon_ScriptExecuted", "联锁", 1), viewModel.WriteScriptStatusText);
            Assert.Equal((ushort)123, factory.Client.LastSingleWrite.Value);
            // 启动监控已建立活动连接，脚本执行不再建临时连接
            Assert.Equal(1, factory.Client.ConnectCount);
        }
        finally
        {
            await group.StopAsync();
        }
    }

    [Fact]
    public async Task 脚本执行_点位缺失时不写入任何步骤()
    {
        var factory = new SingleStubProtocolClientFactory();
        var viewModel = CreateViewModel(CreateProject(new MonitorPointConfig { Name = "Temperature" }), factory, new NullDialogService(confirm: true));
        var script = CreateScriptWithStep(viewModel, "联锁", "Temperature", "123");
        var group = Assert.Single(viewModel.Groups);
        group.DeletePointCommand.Execute(Assert.Single(group.Points));

        await script.ExecuteCommand.ExecuteAsync(null);

        Assert.Equal(DevicePoller.Localization.LangStrings.Format("Mon_ScriptPointMissing", 1), viewModel.WriteScriptStatusText);
        Assert.Equal(0, factory.Client.ConnectCount);
    }

    [Fact]
    public async Task 脚本执行_步骤值非法时不写入任何点位()
    {
        var factory = new SingleStubProtocolClientFactory();
        var viewModel = CreateViewModel(CreateProject(new MonitorPointConfig { Name = "Temperature" }), factory, new NullDialogService(confirm: true));
        var script = CreateScriptWithStep(viewModel, "联锁", "Temperature", "123");
        ((MonitorWriteStepViewModel)script.Steps[0]).ValueText = "bad";

        await script.ExecuteCommand.ExecuteAsync(null);

        Assert.Equal(DevicePoller.Localization.LangStrings.Format("Mon_ScriptStepValueInvalid", 1), viewModel.WriteScriptStatusText);
        Assert.Equal(0, factory.Client.ConnectCount);
    }

    [Fact]
    public async Task 脚本执行_单步失败中止剩余步骤()
    {
        var factory = new SingleStubProtocolClientFactory();
        var project = new PollerProject
        {
            Connections =
            [
                new ConnectionConfig
                {
                    Name = "PLC-A",
                    Settings = new ModbusConnectionSettings { Transport = ModbusTransport.Tcp, Host = "127.0.0.1", Port = 502 },
                },
            ],
            MonitorGroups =
            [
                new MonitorGroupConfig { ConnectionName = "PLC-A", Points = [new MonitorPointConfig { Name = "A点" }] },
                new MonitorGroupConfig { ConnectionName = "PLC-B", Points = [new MonitorPointConfig { Name = "B点", Address = 1 }] },
            ],
        };
        var viewModel = CreateViewModel(project, factory, new NullDialogService(confirm: true));
        var script = CreateScriptWithStep(viewModel, "跨连接", "A点", "1");
        viewModel.SelectedWritePoint = viewModel.WritePointOptions.Single(p => p.PointName == "B点");
        viewModel.NewWriteStepValueText = "2";
        viewModel.AddWriteStepCommand.Execute(null);
        Assert.Equal(2, script.Steps.Count);

        await script.ExecuteCommand.ExecuteAsync(null);

        // PLC-B 连接不存在：第 2 步失败后中止，第 1 步已写入
        Assert.Equal(DevicePoller.Localization.LangStrings.Format("Mon_ScriptPartialFailed", "跨连接", 2), viewModel.WriteScriptStatusText);
        Assert.Equal((ushort)1, factory.Client.LastSingleWrite.Value);
        Assert.Equal(1, factory.Client.ConnectCount);
    }
    [Fact]
    public void 新增点位_行内校验随输入变化并与提交结果同源()
    {
        var viewModel = CreateViewModel();
        Assert.Empty(viewModel.Groups);
        Assert.False(viewModel.CanSubmitNewPoint);

        // 未选连接：保存不可用，提交状态文案同既有逻辑
        viewModel.AddPointCommand.Execute(null);
        Assert.Equal(LangStrings.Get("Mon_SelectConnection"), viewModel.AddPointStatusText);

        viewModel.SelectedSourceConnection = viewModel.SourceConnections[0];
        Assert.True(viewModel.CanSubmitNewPoint);
        Assert.Null(viewModel.NewPointSlaveIdError);

        viewModel.NewPointSlaveId = "300";
        Assert.Equal(LangStrings.Format("Val_SlaveIdRange", 0, 255), viewModel.NewPointSlaveIdError);
        Assert.False(viewModel.CanSubmitNewPoint);
        viewModel.AddPointCommand.Execute(null);
        Assert.Equal(LangStrings.Get("Status_ParseInvalid"), viewModel.AddPointStatusText);
        Assert.Empty(viewModel.Groups);

        viewModel.NewPointSlaveId = "1";
        viewModel.NewPointAddress = "abc";
        Assert.Equal(LangStrings.Get("Val_AddressRange"), viewModel.NewPointAddressError);
        viewModel.NewPointAddress = "0";
        viewModel.NewPointCount = "0";
        Assert.Equal(LangStrings.Get("Val_CountRange"), viewModel.NewPointCountError);
        viewModel.NewPointCount = "3";

        // 功能码切到线圈时数据类型自动纠正为 Bool；手动改回寄存器类型则行内提示不匹配且提交被拒
        viewModel.NewPointFunctionCode = ModbusFunctionCode.ReadCoils;
        Assert.Equal(RegisterDataType.Bool, viewModel.NewPointDataType);
        Assert.Null(viewModel.NewPointTypeError);
        viewModel.NewPointDataType = RegisterDataType.Int16;
        Assert.Equal(LangStrings.Get("Mon_TypeMismatch"), viewModel.NewPointTypeError);
        Assert.False(viewModel.CanSubmitNewPoint);
        viewModel.AddPointCommand.Execute(null);
        Assert.Equal(LangStrings.Get("Mon_TypeMismatch"), viewModel.AddPointStatusText);
        Assert.Empty(viewModel.Groups);

        viewModel.NewPointDataType = RegisterDataType.Bool;
        Assert.True(viewModel.CanSubmitNewPoint);
        viewModel.NewPointName = "线圈";
        viewModel.NewPointTags = "产线A, 产线B";
        viewModel.AddPointCommand.Execute(null);

        var group = Assert.Single(viewModel.Groups);
        Assert.Equal(3, group.Points.Count);
        Assert.Equal(["线圈1", "线圈2", "线圈3"], group.Points.Select(p => p.Name));
        Assert.Equal([0, 1, 2], group.Points.Select(p => (int)p.Address));
        Assert.Equal(LangStrings.Format("Poll_PointsAdded", 3, 0), viewModel.AddPointStatusText);
        Assert.Equal(string.Empty, viewModel.NewPointName);
        Assert.Contains("产线A", Assert.Single(viewModel.TagFilters, t => t.Name == "产线A").Name);

        // 再次提交相同定义全部重复：计数不变，状态文案提示跳过 3 个
        viewModel.AddPointCommand.Execute(null);
        Assert.Equal(3, group.Points.Count);
        Assert.Equal(LangStrings.Format("Poll_PointsAdded", 0, 3), viewModel.AddPointStatusText);
    }

    [Fact]
    public async Task 删除点位_未确认时保留_确认后移除并触发保存()
    {
        var keepDialog = new NullDialogService();
        var keep = CreateViewModel(CreateProject(new MonitorPointConfig { Name = "Temperature" }, new MonitorPointConfig { Name = "Pressure" }), dialogService: keepDialog);
        var keepGroup = Assert.Single(keep.Groups);
        var keepRow = keepGroup.Points[0];
        Assert.Same(keepGroup, keepRow.Owner);
        Assert.Same(keep, keepGroup.Page);
        Assert.Same(keep.RequestDeletePointCommand, keepRow.RequestDeleteCommand);
        Assert.True(keep.RequestDeletePointCommand.CanExecute(keepRow));

        await keep.RequestDeletePointCommand.ExecuteAsync(keepRow);

        Assert.Equal(2, keepGroup.Points.Count);
        Assert.Equal(LangStrings.Get("Mobile_DeletePointTitle"), keepDialog.LastConfirmTitle);
        Assert.Equal(LangStrings.Format("Mobile_DeletePointMessage", "Temperature"), keepDialog.LastConfirmMessage);

        var saveCount = 0;
        var remove = CreateViewModel(
            CreateProject(new MonitorPointConfig { Name = "Temperature" }, new MonitorPointConfig { Name = "Pressure" }, new MonitorPointConfig { Name = "Humidity" }),
            dialogService: new NullDialogService(confirm: true));
        remove.ProjectChanged += (_, _) => saveCount++;
        var removeGroup = Assert.Single(remove.Groups);
        var removeRow = removeGroup.Points[2];
        remove.RequestDeletePointCommand.Execute(removeRow);

        Assert.Equal(2, removeGroup.Points.Count);
        Assert.DoesNotContain(removeRow, removeGroup.Points);
        Assert.Equal(1, saveCount);
    }

    [Fact]
    public async Task 删除点位_分组监控中不可执行且不弹确认()
    {
        var dialog = new NullDialogService(confirm: true);
        var viewModel = CreateViewModel(CreateProject(new MonitorPointConfig { Name = "Temp" }), dialogService: dialog);
        var group = Assert.Single(viewModel.Groups);
        var row = Assert.Single(group.Points);

        group.IsRunning = true;

        Assert.False(viewModel.RequestDeletePointCommand.CanExecute(row));
        await viewModel.RequestDeletePointCommand.ExecuteAsync(row);
        Assert.Single(group.Points);
        Assert.Null(dialog.LastConfirmTitle);
    }

    [Fact]
    public async Task 删除连接下全部点位_未确认时保留_确认后清空并移除分组()
    {
        var keepDialog = new NullDialogService();
        var keep = CreateViewModel(CreateProject(new MonitorPointConfig { Name = "Temperature" }, new MonitorPointConfig { Name = "Pressure" }), dialogService: keepDialog);
        var keepGroup = Assert.Single(keep.Groups);
        Assert.True(keep.RequestClearGroupPointsCommand.CanExecute(keepGroup));

        await keep.RequestClearGroupPointsCommand.ExecuteAsync(keepGroup);

        Assert.Equal(2, keepGroup.Points.Count);
        Assert.Equal(LangStrings.Get("Mobile_DeleteConnectionPointsTitle"), keepDialog.LastConfirmTitle);
        Assert.Equal(LangStrings.Format("Mobile_DeleteConnectionPointsMessage", "PLC-A", 2), keepDialog.LastConfirmMessage);

        var saveCount = 0;
        var remove = CreateViewModel(
            CreateProject(new MonitorPointConfig { Name = "Temperature" }, new MonitorPointConfig { Name = "Pressure" }),
            dialogService: new NullDialogService(confirm: true));
        remove.ProjectChanged += (_, _) => saveCount++;
        var removeGroup = Assert.Single(remove.Groups);

        remove.RequestClearGroupPointsCommand.Execute(removeGroup);

        // 整体清空只触发一次保存；点位清空的分组不再留在列表
        Assert.Empty(removeGroup.Points);
        Assert.Empty(remove.Groups);
        Assert.Equal(1, saveCount);
    }

    [Fact]
    public async Task 删除连接下全部点位_分组监控中或无点位时不可执行且不弹确认()
    {
        var dialog = new NullDialogService(confirm: true);
        var viewModel = CreateViewModel(CreateProject(new MonitorPointConfig { Name = "Temp" }), dialogService: dialog);
        var group = Assert.Single(viewModel.Groups);

        group.IsRunning = true;

        Assert.False(viewModel.RequestClearGroupPointsCommand.CanExecute(group));
        await viewModel.RequestClearGroupPointsCommand.ExecuteAsync(group);
        Assert.Single(group.Points);
        Assert.Null(dialog.LastConfirmTitle);

        group.IsRunning = false;
        group.ClearPoints();
        Assert.False(viewModel.RequestClearGroupPointsCommand.CanExecute(group));
    }

    private static PollerProject CreateProject(params MonitorPointConfig[] points)
        => new()
        {
            Connections =
            [
                new ConnectionConfig
                {
                    Name = "PLC-A",
                    Settings = new ModbusConnectionSettings { Transport = ModbusTransport.Tcp, Host = "127.0.0.1", Port = 502 },
                },
            ],
            MonitorGroups =
            [
                new MonitorGroupConfig { ConnectionName = "PLC-A", Points = [.. points] },
            ],
        };

    [Fact]
    public void 删除连接_级联移除其监控分组与点位并刷新写入点位选项()
    {
        var (client, viewModel, _, saveCount) = CreateWithTwoConnections();
        client.Connections.RemoveAt(0);

        var remaining = Assert.Single(viewModel.Groups);
        Assert.Equal("PLC-B", remaining.ConnectionName);
        Assert.Equal("PLC-B", Assert.Single(viewModel.WritePointOptions).Group.ConnectionName);
        Assert.Equal(1, saveCount.Value);
    }

    [Fact]
    public void 删除连接_无监控分组时不触发保存()
    {
        var (client, viewModel, _, saveCount) = CreateWithTwoConnections();
        viewModel.Groups.RemoveAt(0);

        client.Connections.RemoveAt(0);

        Assert.Equal(0, saveCount.Value);
        Assert.Single(viewModel.Groups);
    }

    private static (PlcClientViewModel Client, PlcMonitorViewModel Monitor, NullDialogService Dialog, StrongBox<int> SaveCount) CreateWithTwoConnections()
    {
        var project = new PollerProject
        {
            Connections = [new ConnectionConfig { Name = "PLC-A" }, new ConnectionConfig { Name = "PLC-B" }],
            MonitorGroups =
            [
                new MonitorGroupConfig { ConnectionName = "PLC-A", Points = [new MonitorPointConfig { Name = "Temp" }] },
                new MonitorGroupConfig { ConnectionName = "PLC-B", Points = [new MonitorPointConfig { Name = "Humidity" }] },
            ],
        };
        var factory = new StubProtocolClientFactory();
        var dialog = new NullDialogService();
        var client = new PlcClientViewModel(factory, dialog, project);
        var monitor = new PlcMonitorViewModel(factory, client, project, dialog);
        var saveCount = new StrongBox<int>(0);
        monitor.ProjectChanged += (_, _) => saveCount.Value++;
        return (client, monitor, dialog, saveCount);
    }

    [Fact]
    public async Task 连接改名_监控分组点位行与写入脚本步骤同步引用新名()
    {
        var (client, viewModel, dialog, saveCount) = CreateWithTwoConnections();
        var script = CreateScriptWithStep(viewModel, "写入脚本", "Temp", "1");
        var plcA = client.Connections[0];
        dialog.ConnectionResult = new ConnectionDialogResult("PLC-A2", string.Empty, plcA.BuildSettings());
        var savesBefore = saveCount.Value;

        await client.EditConnectionCommand.ExecuteAsync(plcA);

        var group = Assert.Single(viewModel.Groups, g => g.ConnectionName == "PLC-A2");
        Assert.Equal("PLC-A2", Assert.Single(group.Points).OwnerConnectionName);
        var step = Assert.Single(script.Steps);
        Assert.Equal("PLC-A2", ((MonitorWriteStepViewModel)step).ConnectionName);
        Assert.False(step.IsPointMissing);
        Assert.Equal("Temp", step.PointNameDisplay);
        Assert.Equal(savesBefore + 1, saveCount.Value);
    }

    private static PlcMonitorViewModel CreateViewModel(params string[] pointNames)
        => CreateViewModel(CreateProject(pointNames.Select(name => new MonitorPointConfig { Name = name }).ToArray()));

    private static PlcMonitorViewModel CreateViewModel(PollerProject project, IProtocolClientFactory? factory = null, NullDialogService? dialogService = null)
    {
        var testFactory = factory ?? new StubProtocolClientFactory();
        var testDialog = dialogService ?? new NullDialogService();
        return new PlcMonitorViewModel(
            testFactory,
            new PlcClientViewModel(testFactory, testDialog, project),
            project,
            testDialog);
    }

    private static MonitorWriteScriptViewModel CreateScriptWithStep(
        PlcMonitorViewModel viewModel, string scriptName, string pointName, string valueText)
    {
        viewModel.NewWriteScriptName = scriptName;
        viewModel.AddWriteScriptCommand.Execute(null);
        var script = Assert.Single(viewModel.WriteScripts);
        viewModel.RefreshWritePointOptions();
        viewModel.SelectedWritePoint = viewModel.WritePointOptions.Single(p => p.PointName == pointName);
        viewModel.NewWriteStepValueText = valueText;
        viewModel.AddWriteStepCommand.Execute(null);
        Assert.Single(script.Steps);
        return script;
    }
}
