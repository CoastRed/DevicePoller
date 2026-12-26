using System.Text;
using DevicePoller.Core.History;
using DevicePoller.Core.Modbus;
using DevicePoller.Core.Polling;
using DevicePoller.Core.Tests.TestDoubles;
using Xunit;

namespace DevicePoller.Core.Tests.History;

public sealed class HistoryStoreTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 12, 26, 8, 0, 0, TimeSpan.Zero);

    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"history-{Guid.NewGuid():N}");
    private readonly SqliteHistoryStore _store;

    public HistoryStoreTests() => _store = new SqliteHistoryStore(Path.Combine(_directory, "history.db"));

    public void Dispose()
    {
        _store.Dispose();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void 未写入前不建库_查询与清理均为空操作()
    {
        _store.Prune(Start, TimeSpan.FromDays(1), 1024);

        Assert.Empty(_store.Query(Start, Start.AddDays(1)));
        Assert.False(Directory.Exists(_directory));
    }

    [Fact]
    public void 批量写入_按时间段查询_值与类型保持()
    {
        _store.Append(
        [
            new HistorySample(Series(0), Start, 9_007_199_254_740_993L),
            new HistorySample(Series(1), Start, 23.5),
            new HistorySample(Series(2), Start.AddSeconds(1), "18446744073709551615"),
            new HistorySample(Series(3), Start.AddSeconds(2), null),
        ]);

        var rows = _store.Query(Start.AddSeconds(0), Start.AddSeconds(1)).ToList();

        Assert.Equal(new object[] { 9_007_199_254_740_993L, 23.5, "18446744073709551615" }, rows.Select(r => r.Value));
        Assert.Equal(Series(0), rows[0].Series);
        Assert.Null(Assert.Single(_store.Query(Start.AddSeconds(2), Start.AddDays(1))).Value);
    }

    [Fact]
    public void 同一点位改名后沿用曲线_单位变化另起曲线()
    {
        _store.Append([new HistorySample(Series(0) with { Name = "旧名", Unit = "℃" }, Start, 1L)]);
        _store.Append([new HistorySample(Series(0) with { Name = "新名", Unit = "℃" }, Start.AddSeconds(1), 2L)]);
        _store.Append([new HistorySample(Series(0) with { Name = "新名", Unit = "℉" }, Start.AddSeconds(2), 3L)]);

        var rows = _store.Query(Start, Start.AddDays(1)).ToList();

        Assert.Equal(["新名", "新名", "新名"], rows.Select(r => r.Series.Name));
        Assert.Equal(["℃", "℃", "℉"], rows.Select(r => r.Series.Unit));
    }

    [Fact]
    public void 清理_删除超过保留期的采样()
    {
        _store.Append([new HistorySample(Series(0), Start.AddDays(-8), 1L), new HistorySample(Series(0), Start.AddDays(-6), 2L)]);

        _store.Prune(Start, TimeSpan.FromDays(7), long.MaxValue);

        Assert.Equal(2L, Assert.Single(_store.Query(Start.AddDays(-30), Start)).Value);
    }

    [Fact]
    public void 清理_超出容量时删最早的并收缩文件()
    {
        _store.Append([.. Enumerable.Range(0, 20000).Select(i => new HistorySample(Series(0), Start.AddSeconds(i), (long)i))]);
        _store.Prune(Start.AddDays(1), TimeSpan.FromDays(7), long.MaxValue);
        var path = Path.Combine(_directory, "history.db");
        var before = new FileInfo(path).Length;

        _store.Prune(Start.AddDays(1), TimeSpan.FromDays(7), before / 2);

        var rows = _store.Query(Start, Start.AddDays(1)).ToList();
        Assert.InRange(rows.Count, 1, 15000);
        Assert.Equal(19999L, rows[^1].Value);
        Assert.True(new FileInfo(path).Length <= before / 2, $"{new FileInfo(path).Length} > {before / 2}");
    }

    [Fact]
    public async Task 录制器_后台落库_Flush后可查()
    {
        using var recorder = new HistoryRecorder(_store, new CapturingLogger()) { Retention = TimeSpan.FromDays(36500) };

        recorder.Record([new HistorySample(Series(0), Start, 1L)]);
        await recorder.FlushAsync();

        Assert.Single(recorder.Query(Start, Start));
    }

    [Fact]
    public async Task 录制器_队列满时丢弃并记日志()
    {
        using var gate = new ManualResetEventSlim();
        var logger = new CapturingLogger();
        using var recorder = new HistoryRecorder(new BlockingStore(gate), logger, capacity: 2);

        for (var i = 0; i < 20; i++)
        {
            recorder.Record([new HistorySample(Series(0), Start, (long)i)]);
        }

        Assert.True(recorder.DroppedSamples > 0);
        gate.Set();
        await recorder.FlushAsync();
        Assert.Contains(logger.Entries, entry => entry.Message.Contains("丢弃"));
    }

    [Fact]
    public void 导出CSV_失败采样值为空_名称转义()
    {
        using var stream = new MemoryStream();

        var count = HistoryCsv.Write(
            stream,
            [new HistorySample(Series(0) with { Name = "a,b", BitIndex = 3 }, Start, 1L), new HistorySample(Series(1), Start, null)],
            english: false);

        var lines = Encoding.UTF8.GetString(stream.ToArray()).TrimStart('\uFEFF').Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, count);
        Assert.Equal("时间,连接名,名称,从站号,功能码,地址,位号,值,单位", lines[0]);
        Assert.EndsWith(",PLC-A,\"a,b\",1,3,0,3,1,", lines[1]);
        Assert.EndsWith(",PLC-A,p,1,3,1,,,", lines[2]);
    }

    [Theory]
    [InlineData(RegisterDataType.UInt16, null, "0.1", 23.5)]
    [InlineData(RegisterDataType.UInt16, null, "1", 235L)]
    [InlineData(RegisterDataType.UInt16, 1, "1", 1L)]
    public void 工程值取数(RegisterDataType type, int? bit, string scale, object expected)
    {
        var transform = new PointValueTransform { BitIndex = bit, Scale = decimal.Parse(scale, System.Globalization.CultureInfo.InvariantCulture) };

        Assert.Equal(expected, transform.ToHistoryValue(type, new PointValue(false, [235])));
    }

    private static HistorySeries Series(ushort address)
        => new("PLC-A", 1, ModbusFunctionCode.ReadHoldingRegisters, address, RegisterDataType.Int16, null, "p", "");

    private sealed class BlockingStore(ManualResetEventSlim gate) : IHistoryStore
    {
        public void Append(IReadOnlyList<HistorySample> samples) => gate.Wait();

        public IEnumerable<HistorySample> Query(DateTimeOffset from, DateTimeOffset to) => [];

        public void Prune(DateTimeOffset now, TimeSpan retention, long maxBytes)
        {
        }

        public void Dispose()
        {
        }
    }
}
