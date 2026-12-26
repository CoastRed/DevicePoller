using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using DevicePoller.Core.Polling;
using DevicePoller.Core.Tests.TestDoubles;
using DevicePoller.Localization;
using DevicePoller.ViewModels.Plc;
using Xunit;

namespace DevicePoller.Core.Tests.ViewModels.Plc;

public sealed class MonitorTransformTests
{
    private readonly SingleStubProtocolClientFactory _factory = new();
    private readonly NullDialogService _dialog = new(confirm: true);

    [Fact]
    public async Task 读取_按工程值显示并保留原始值()
    {
        var row = SingleRow(CreatePage(new MonitorPointConfig { Scale = 0.1m, Unit = "℃" }));
        _factory.Client.HoldingRegisterResults.Enqueue([235]);

        await row.ReadOnceCommand!.ExecuteAsync(row);

        Assert.Equal("23.5 ℃", row.Value);
        Assert.Equal(LangStrings.Format("Mon_RawValue", "235"), row.RawValueHint);
    }

    [Fact]
    public void 缺省点位_不显示原始值提示()
    {
        var row = SingleRow(CreatePage(new MonitorPointConfig()));

        row.Update(new PointValue(false, [235]));

        Assert.Equal("235", row.Value);
        Assert.Null(row.RawValueHint);
        Assert.True(row.CanQuickWrite);
    }

    [Fact]
    public async Task 行内写值_按工程值反算后下发()
    {
        var row = SingleRow(CreatePage(new MonitorPointConfig { Scale = 0.1m }));
        row.WriteValue = "25.55";

        await row.WriteCommand!.ExecuteAsync(row);

        Assert.Equal((ushort)256, _factory.Client.LastSingleWrite.Value);
        Assert.Contains("25.6", row.Owner!.LastWriteStatusText);
        Assert.False(row.CanQuickWrite);
    }

    [Fact]
    public async Task 脚本步骤值_按工程值执行()
    {
        var page = CreatePage(new MonitorPointConfig { Scale = 0.1m });
        var script = AddScript(page, "30.5");

        await script.ExecuteCommand.ExecuteAsync(null);

        Assert.Equal((ushort)305, _factory.Client.LastSingleWrite.Value);
    }

    [Fact]
    public async Task 改倍率_点位被脚本引用时需确认()
    {
        var page = CreatePage(new MonitorPointConfig());
        AddScript(page, "10");
        var row = SingleRow(page);
        row.BeginTransformEditCommand.Execute(null);
        row.ScaleText = "0.1";

        await page.ApplyPointTransformCommand.ExecuteAsync(row);

        Assert.Equal(LangStrings.Get("Mon_ScaleChangeTitle"), _dialog.LastConfirmTitle);
        Assert.Equal(0.1m, row.Transform.Scale);
    }

    [Fact]
    public async Task 改倍率_取消确认则保持原配置()
    {
        var dialog = new NullDialogService();
        var page = CreatePage(dialog, new MonitorPointConfig());
        AddScript(page, "10");
        var row = SingleRow(page);
        row.BeginTransformEditCommand.Execute(null);
        row.ScaleText = "0.1";

        await page.ApplyPointTransformCommand.ExecuteAsync(row);

        Assert.True(row.Transform.IsIdentity);
    }

    [Fact]
    public async Task 应用换算_重显当前值并保存_非法输入保留原配置()
    {
        var page = CreatePage(new MonitorPointConfig());
        var saves = 0;
        page.ProjectChanged += (_, _) => saves++;
        var row = SingleRow(page);
        row.Update(new PointValue(false, [235]));
        row.BeginTransformEditCommand.Execute(null);
        row.ScaleText = "0";

        await page.ApplyPointTransformCommand.ExecuteAsync(row);

        Assert.Equal(LangStrings.Get("Val_Scale"), row.TransformError);
        Assert.Equal(0, saves);

        row.ScaleText = "0.1";
        await page.ApplyPointTransformCommand.ExecuteAsync(row);

        Assert.Null(row.TransformError);
        Assert.Equal("23.5", row.Value);
        Assert.Equal(1, saves);
        Assert.Null(_dialog.LastConfirmTitle);
    }

    [Fact]
    public void 同一寄存器的两个位点位可并存_且不可写()
    {
        var page = CreatePage(new MonitorPointConfig { DataType = RegisterDataType.UInt16, BitIndex = 0 });
        var group = Assert.Single(page.Groups);

        Assert.True(group.TryAddPoint(1, "位1", ModbusFunctionCode.ReadHoldingRegisters, 0, RegisterDataType.UInt16, null, new PointValueTransform { BitIndex = 1 }));
        Assert.True(group.TryAddPoint(1, "整值", ModbusFunctionCode.ReadHoldingRegisters, 0, RegisterDataType.UInt16));
        Assert.False(group.TryAddPoint(1, "重复", ModbusFunctionCode.ReadHoldingRegisters, 0, RegisterDataType.UInt16, null, new PointValueTransform { BitIndex = 1 }));

        page.RefreshWritePointOptions();
        Assert.Equal("整值", Assert.Single(page.WritePointOptions).Row.Name);
        Assert.Equal(["整值", "", "位1"], group.Points.Select(p => p.Name));
    }

    [Fact]
    public void 新增点位_带换算配置_导出后保留_表单复位()
    {
        var page = CreatePage(new MonitorPointConfig());
        page.SelectedSourceConnection = page.SourceConnections[0];
        page.NewPointAddress = "10";
        page.NewPointScale = "0.1";
        page.NewPointUnit = "℃";

        page.AddPointCommand.Execute(null);

        var added = page.ExportMonitorGroups()[0].Points.Single(p => p.Address == 10);
        Assert.Equal((0.1m, "℃"), (added.Scale, added.Unit));
        Assert.Equal("1", page.NewPointScale);
    }

    [Fact]
    public void 新增点位_位号用于非16位类型时不可提交()
    {
        var page = CreatePage(new MonitorPointConfig());
        page.SelectedSourceConnection = page.SourceConnections[0];
        page.NewPointDataType = RegisterDataType.Float32;
        page.NewPointBitIndex = "3";

        Assert.Equal(LangStrings.Get("Val_BitType"), page.NewPointTransformError);
        Assert.False(page.CanSubmitNewPoint);
    }

    private static MonitorPointRow SingleRow(PlcMonitorViewModel page)
        => Assert.Single(Assert.Single(page.Groups).Points);

    private static MonitorWriteScriptViewModel AddScript(PlcMonitorViewModel page, string valueText)
    {
        page.NewWriteScriptName = "脚本";
        page.AddWriteScriptCommand.Execute(null);
        page.RefreshWritePointOptions();
        page.NewWriteStepValueText = valueText;
        page.AddWriteStepCommand.Execute(null);
        var script = Assert.Single(page.WriteScripts);
        Assert.Single(script.Steps);
        return script;
    }

    private PlcMonitorViewModel CreatePage(MonitorPointConfig point) => CreatePage(_dialog, point);

    private PlcMonitorViewModel CreatePage(NullDialogService dialog, MonitorPointConfig point)
    {
        var project = new PollerProject
        {
            Connections = [new ConnectionConfig { Name = "PLC-A" }],
            MonitorGroups = [new MonitorGroupConfig { ConnectionName = "PLC-A", Points = [point] }],
        };
        return new PlcMonitorViewModel(_factory, new PlcClientViewModel(_factory, dialog, project), project, dialog);
    }
}
