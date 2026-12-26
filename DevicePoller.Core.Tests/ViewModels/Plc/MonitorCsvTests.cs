using System.Text;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using DevicePoller.Core.Tests.TestDoubles;
using DevicePoller.Localization;
using DevicePoller.ViewModels.Plc;
using Xunit;

namespace DevicePoller.Core.Tests.ViewModels.Plc;

public sealed class MonitorCsvTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"points-{Guid.NewGuid():N}.csv");

    public void Dispose() => File.Delete(_path);

    [Fact]
    public async Task 导出后原样导入_无新增()
    {
        var dialog = new NullDialogService(confirm: true) { SaveFilePath = _path, OpenFilePath = _path };
        var page = CreatePage(dialog,
            new MonitorPointConfig { Name = "温度", Scale = 0.1m },
            new MonitorPointConfig { DataType = RegisterDataType.UInt16, BitIndex = 2 },
            new MonitorPointConfig { FunctionCode = ModbusFunctionCode.ReadCoils, DataType = RegisterDataType.Bool });
        var saves = 0;
        page.ProjectChanged += (_, _) => saves++;

        await page.ExportPointsCommand.ExecuteAsync(null);
        await page.ImportPointsCommand.ExecuteAsync(null);

        Assert.Equal(3, Assert.Single(page.Groups).Points.Count);
        Assert.Equal(LangStrings.Format("Csv_Imported", 0, 3, 0), page.AddPointStatusText);
        Assert.Equal(0, saves);
    }

    [Fact]
    public async Task 含错误行_只导入合法行并列出原因_文件内重复计为重复()
    {
        File.WriteAllText(_path, "连接名,名称,从站号,功能码,地址,数据类型\nPLC-A,新点,1,3,5,Int16\nPLC-A,重复,1,3,5,Int16\nPLC-X,错,1,3,0,Int16\n", Encoding.UTF8);
        var dialog = new NullDialogService(confirm: true) { OpenFilePath = _path };
        var page = CreatePage(dialog, new MonitorPointConfig());
        var saves = 0;
        page.ProjectChanged += (_, _) => saves++;

        await page.ImportPointsCommand.ExecuteAsync(null);

        Assert.Contains(LangStrings.Format("Csv_Preview", 1, 1, 1), dialog.LastConfirmMessage);
        Assert.Contains(LangStrings.Format("Csv_ErrorLine", 4, LangStrings.Get("Csv_ErrConnection") + " (PLC-X)"), dialog.LastConfirmMessage);
        Assert.Equal(["", "新点"], Assert.Single(page.Groups).Points.Select(p => p.Name));
        Assert.Equal(1, saves);
    }

    [Fact]
    public async Task 取消预览_不导入()
    {
        File.WriteAllText(_path, "连接名,从站号,功能码,地址,数据类型\nPLC-A,1,3,5,Int16\n", Encoding.UTF8);
        var page = CreatePage(new NullDialogService { OpenFilePath = _path }, new MonitorPointConfig());

        await page.ImportPointsCommand.ExecuteAsync(null);

        Assert.Single(Assert.Single(page.Groups).Points);
    }

    [Fact]
    public async Task 监控运行中_禁用导入()
    {
        var page = CreatePage(new NullDialogService(), new MonitorPointConfig());
        Assert.True(page.ImportPointsCommand.CanExecute(null));

        await page.StartAllCommand.ExecuteAsync(null);
        try
        {
            Assert.False(page.ImportPointsCommand.CanExecute(null));
        }
        finally
        {
            await page.StopAllCommand.ExecuteAsync(null);
        }
    }

    private static PlcMonitorViewModel CreatePage(NullDialogService dialog, params MonitorPointConfig[] points)
    {
        var factory = new StubProtocolClientFactory();
        var project = new PollerProject
        {
            Connections = [new ConnectionConfig { Name = "PLC-A" }],
            MonitorGroups = [new MonitorGroupConfig { ConnectionName = "PLC-A", Points = [.. points] }],
        };
        return new PlcMonitorViewModel(factory, new PlcClientViewModel(factory, dialog, project), project, dialog);
    }
}
