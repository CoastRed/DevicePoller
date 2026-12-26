using DevicePoller.Core.Configuration;
using DevicePoller.Core.History;
using DevicePoller.Core.Modbus;
using DevicePoller.Core.Polling;
using DevicePoller.Core.Tests.TestDoubles;
using DevicePoller.Localization;
using DevicePoller.ViewModels.Plc;
using Xunit;

namespace DevicePoller.Core.Tests.ViewModels.Plc;

public sealed class MonitorTrendTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"trend-{Guid.NewGuid():N}");
    private readonly HistoryRecorder _recorder;

    public MonitorTrendTests()
        => _recorder = new HistoryRecorder(new SqliteHistoryStore(Path.Combine(_directory, "history.db")), new CapturingLogger());

    public void Dispose()
    {
        _recorder.Dispose();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void 实时曲线_选中后的读数入图_读取失败为断点_取消选中移除()
    {
        var page = CreatePage(new MonitorPointConfig { Name = "温度", Scale = 0.1m, Unit = "℃" });
        page.IsTrendOpen = true;
        var item = Assert.Single(page.TrendPoints);
        item.Row.Update(new PointValue(false, [100]));

        item.IsSelected = true;
        item.Row.Update(new PointValue(false, [235]));
        item.Row.MarkReadFailed();
        page.RefreshTrend();

        var line = Assert.Single(page.TrendLines);
        Assert.Equal(23.5, line.Data.Values[0]);
        Assert.True(double.IsNaN(line.Data.Values[1]));
        Assert.Equal("—", item.ValueText);

        item.IsSelected = false;

        Assert.Empty(page.TrendLines);
    }

    [Fact]
    public void 最多八条_第九条被拒()
    {
        var page = CreatePage([.. Enumerable.Range(0, 9).Select(i => new MonitorPointConfig { Address = (ushort)i })]);
        page.IsTrendOpen = true;

        foreach (var item in page.TrendPoints)
        {
            item.IsSelected = true;
        }

        Assert.Equal(PlcMonitorViewModel.MaxTrendLines, page.TrendLines.Count);
        Assert.False(page.TrendPoints[^1].IsSelected);
        Assert.Equal(LangStrings.Format("Trend_TooMany", 8), page.TrendStatusText);
    }

    [Fact]
    public void 缩放即暂停并保持视图_继续后重新跟随()
    {
        var page = CreatePage(new MonitorPointConfig());
        page.IsTrendOpen = true;
        var item = Assert.Single(page.TrendPoints);
        item.IsSelected = true;
        item.Row.Update(new PointValue(false, [1]));

        page.HoldTrendView();

        Assert.True(page.IsTrendPaused);
        Assert.False(page.TrendAutoFit);
        Assert.Empty(Assert.Single(page.TrendLines).Data.Values);

        page.IsTrendPaused = false;

        Assert.True(page.TrendAutoFit);
        Assert.Single(Assert.Single(page.TrendLines).Data.Values);
    }

    [Fact]
    public void 游标_显示该时刻的值()
    {
        var page = CreatePage(new MonitorPointConfig { Unit = "kPa" });
        page.IsTrendOpen = true;
        var item = Assert.Single(page.TrendPoints);
        item.IsSelected = true;
        item.Row.Update(new PointValue(false, [42]));
        page.RefreshTrend();

        page.SetTrendCursor(DateTime.Now.AddSeconds(1));
        Assert.Equal("42 kPa", item.ValueText);

        page.SetTrendCursor(DateTime.Now.AddHours(-1));
        Assert.Equal("—", item.ValueText);
    }

    [Fact]
    public async Task 历史曲线_只取所选点位并按时间段载入()
    {
        var page = CreatePage(new MonitorPointConfig { Name = "温度" }, new MonitorPointConfig { Name = "压力", Address = 1 });
        var now = DateTimeOffset.Now;
        var series = new HistorySeries("PLC-A", 1, ModbusFunctionCode.ReadHoldingRegisters, 0, RegisterDataType.Int16, null, "温度", "");
        _recorder.Record(
        [
            new HistorySample(series, now.AddMinutes(-10), 1L),
            new HistorySample(series, now.AddMinutes(-9), 2L),
            new HistorySample(series with { Address = 1 }, now.AddMinutes(-9), 7L),
            new HistorySample(series, now.AddHours(-5), 99L),
        ]);
        await _recorder.FlushAsync();
        page.IsTrendOpen = true;
        page.TrendPoints[0].IsSelected = true;

        page.IsTrendHistory = true;
        await page.LoadTrendHistoryCommand.ExecuteAsync(null);

        var values = Assert.Single(page.TrendLines).Data.Values.Where(v => !double.IsNaN(v));
        Assert.Equal([1d, 2d], values);
        Assert.Equal(LangStrings.Format("Trend_Loaded", 2), page.TrendStatusText);
    }

    private PlcMonitorViewModel CreatePage(params MonitorPointConfig[] points)
    {
        var factory = new StubProtocolClientFactory();
        var dialog = new NullDialogService();
        var project = new PollerProject
        {
            Connections = [new ConnectionConfig { Name = "PLC-A" }],
            MonitorGroups = [new MonitorGroupConfig { ConnectionName = "PLC-A", Points = [.. points] }],
        };
        return new PlcMonitorViewModel(factory, new PlcClientViewModel(factory, dialog, project), project, dialog, _recorder);
    }
}
