using DevicePoller.Core.Configuration;
using DevicePoller.Core.History;
using DevicePoller.Core.Modbus;
using DevicePoller.Core.Tests.TestDoubles;
using DevicePoller.Localization;
using DevicePoller.ViewModels.Plc;
using Xunit;

namespace DevicePoller.Core.Tests.ViewModels.Plc;

public sealed class MonitorRecordingTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"recording-{Guid.NewGuid():N}");
    private readonly HistoryRecorder _recorder;

    public MonitorRecordingTests()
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
    public async Task 录制点位被筛选隐藏仍采集_其余隐藏点位不读()
    {
        var factory = new SingleStubProtocolClientFactory();
        var addresses = new System.Collections.Concurrent.ConcurrentBag<ushort>();
        factory.Client.OnRead = () => addresses.Add(factory.Client.LastHoldingRead.Start);
        var page = CreatePage(factory,
            new MonitorPointConfig { Name = "录制", Address = 0, IsRecorded = true, Scale = 0.1m },
            new MonitorPointConfig { Name = "显示", Address = 10 },
            new MonitorPointConfig { Name = "隐藏", Address = 20 });
        page.PointSearchText = "显示";

        var samples = await RunUntilRecordedAsync(page);

        Assert.All(samples, sample => Assert.Equal(("录制", 0.0), (sample.Series.Name, sample.Value)));
        Assert.Equal([(ushort)0, (ushort)10], addresses.Distinct().Order());
    }

    [Fact]
    public async Task 整组被筛掉_全部开始仍启动并录制_全部停止一并停掉()
    {
        var page = CreatePage(new MonitorPointConfig { Name = "录制", IsRecorded = true });
        page.PointSearchText = "不匹配任何点位";
        Assert.Empty(page.FilteredGroups);

        await RunUntilRecordedAsync(page);

        Assert.False(page.IsAnyRunning);
        Assert.False(Assert.Single(page.Groups).IsRunning);
    }

    [Fact]
    public async Task 读取失败_记空值()
    {
        var factory = new SingleStubProtocolClientFactory();
        factory.Client.FailReadHoldingTimes = int.MaxValue;
        factory.Client.ReadHoldingException = new TimeoutException();
        var page = CreatePage(factory, new MonitorPointConfig { IsRecorded = true });

        var samples = await RunUntilRecordedAsync(page);

        Assert.All(samples, sample => Assert.Null(sample.Value));
    }

    [Fact]
    public async Task 开启录制_经点位设置应用并随工程保存()
    {
        var page = CreatePage(new MonitorPointConfig());
        var saves = 0;
        page.ProjectChanged += (_, _) => saves++;
        var row = Assert.Single(Assert.Single(page.Groups).Points);
        row.BeginTransformEditCommand.Execute(null);
        row.IsRecordedDraft = true;

        await page.ApplyPointTransformCommand.ExecuteAsync(row);

        Assert.True(row.IsRecorded);
        Assert.Equal(1, saves);
        Assert.True(page.ExportMonitorGroups()[0].Points[0].IsRecorded);
        Assert.Equal(LangStrings.Format("Hist_RecordedCount", 1), page.RecordedCountText);
    }

    [Fact]
    public async Task 导出_按时间段写出CSV()
    {
        var path = Path.Combine(_directory, "out.csv");
        var page = CreatePage(new NullDialogService { SaveFilePath = path }, new StubProtocolClientFactory(), new MonitorPointConfig { IsRecorded = true });
        var recorded = await RunUntilRecordedAsync(page);
        page.BeginHistoryExportCommand.Execute(null);

        await page.ExportHistoryCommand.ExecuteAsync(null);

        Assert.Equal(LangStrings.Format("Hist_Exported", recorded.Count), page.HistoryStatusText);
        Assert.Equal(recorded.Count + 1, File.ReadAllLines(path).Length);
    }

    [Fact]
    public async Task 导出_时间范围非法时提示()
    {
        var page = CreatePage(new MonitorPointConfig());
        page.ExportFromText = "昨天";

        await page.ExportHistoryCommand.ExecuteAsync(null);

        Assert.Equal(LangStrings.Get("Hist_InvalidRange"), page.HistoryStatusText);
    }

    [Fact]
    public void 保留设置_有效值生效并保存_非法值忽略()
    {
        var page = CreatePage(new MonitorPointConfig());
        var saves = 0;
        page.ProjectChanged += (_, _) => saves++;

        page.RetentionDaysText = "30";
        page.MaxHistorySizeText = "0";

        Assert.Equal((30, 500), (page.ExportHistorySettings().RetentionDays, page.ExportHistorySettings().MaxSizeMb));
        Assert.Equal(TimeSpan.FromDays(30), _recorder.Retention);
        Assert.Equal(1, saves);
    }

    // 启动监控直到至少落了两条记录后停止
    private async Task<List<HistorySample>> RunUntilRecordedAsync(PlcMonitorViewModel page)
    {
        await page.StartAllCommand.ExecuteAsync(null);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            await Task.Delay(50);
            await _recorder.FlushAsync();
            if (_recorder.Query(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddMinutes(1)).Count() >= 2)
            {
                break;
            }
        }

        await page.StopAllCommand.ExecuteAsync(null);
        await _recorder.FlushAsync();
        var samples = _recorder.Query(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddMinutes(1)).ToList();
        Assert.True(samples.Count >= 2, $"只记录到 {samples.Count} 条");
        return samples;
    }

    private PlcMonitorViewModel CreatePage(params MonitorPointConfig[] points)
        => CreatePage(new NullDialogService(), new StubProtocolClientFactory(), points);

    private PlcMonitorViewModel CreatePage(SingleStubProtocolClientFactory factory, params MonitorPointConfig[] points)
        => CreatePage(new NullDialogService(), factory, points);

    private PlcMonitorViewModel CreatePage(NullDialogService dialog, DevicePoller.Core.Abstractions.IProtocolClientFactory factory, params MonitorPointConfig[] points)
    {
        var project = new PollerProject
        {
            Connections = [new ConnectionConfig { Name = "PLC-A", Polling = null }],
            MonitorGroups = [new MonitorGroupConfig { ConnectionName = "PLC-A", Points = [.. points] }],
        };
        return new PlcMonitorViewModel(factory, new PlcClientViewModel(factory, dialog, project), project, dialog, _recorder);
    }
}
