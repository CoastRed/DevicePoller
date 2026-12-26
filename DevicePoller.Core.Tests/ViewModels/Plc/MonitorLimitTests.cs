using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using DevicePoller.Core.Polling;
using DevicePoller.Core.Tests.TestDoubles;
using DevicePoller.Localization;
using DevicePoller.ViewModels.Plc;
using Serilog;
using Serilog.Events;
using Xunit;

namespace DevicePoller.Core.Tests.ViewModels.Plc;

public sealed class MonitorLimitTests
{
    // 全局日志器与其它用例共享，按唯一连接名筛出本用例的记录
    private readonly string _connection = "超限-" + Guid.NewGuid().ToString("N");

    [Fact]
    public void 越限与恢复各记一次_持续越限不重复()
    {
        var sink = new CapturingSerilogSink();
        var previous = Log.Logger;
        Log.Logger = new LoggerConfiguration().WriteTo.Sink(sink).CreateLogger();
        try
        {
            var row = SingleRow(CreatePage(new MonitorPointConfig { Scale = 0.1m, LowLimit = 0, HighLimit = 30 }));

            foreach (var raw in new ushort[] { 250, 310, 320, 200, 210 })
            {
                row.Update(new PointValue(false, [raw]));
            }

            var events = sink.Events.Where(e => CapturingSerilogSink.Property(e, "Connection") == _connection).ToList();
            Assert.Equal([LogEventLevel.Warning, LogEventLevel.Information], events.Select(e => e.Level));
            Assert.Equal("31", CapturingSerilogSink.Property(events[0], "Value"));
            Assert.False(row.IsOverLimit);
        }
        finally
        {
            Log.Logger = previous;
        }
    }

    [Theory]
    [InlineData(-10, true)]
    [InlineData(0, false)]
    [InlineData(100, false)]
    [InlineData(101, true)]
    public void 边界值不算超限(short raw, bool expected)
    {
        var row = SingleRow(CreatePage(new MonitorPointConfig { LowLimit = 0, HighLimit = 100 }));

        row.Update(new PointValue(false, [(ushort)raw]));

        Assert.Equal(expected, row.IsOverLimit);
    }

    [Fact]
    public async Task 设置上下限_立即按当前值判定_清空后取消高亮()
    {
        var page = CreatePage(new MonitorPointConfig());
        var row = SingleRow(page);
        row.Update(new PointValue(false, [50]));
        row.BeginTransformEditCommand.Execute(null);
        row.HighLimitText = "40";

        await page.ApplyPointTransformCommand.ExecuteAsync(row);

        Assert.True(row.IsOverLimit);
        Assert.Equal(40m, page.ExportMonitorGroups()[0].Points[0].HighLimit);

        row.BeginTransformEditCommand.Execute(null);
        row.HighLimitText = "";
        await page.ApplyPointTransformCommand.ExecuteAsync(row);

        Assert.False(row.IsOverLimit);
    }

    [Theory]
    [InlineData("a", "", "Val_Limit")]
    [InlineData("10", "5", "Val_LimitOrder")]
    public async Task 上下限非法_提示且保持原值(string low, string high, string errorKey)
    {
        var page = CreatePage(new MonitorPointConfig());
        var row = SingleRow(page);
        row.BeginTransformEditCommand.Execute(null);
        row.LowLimitText = low;
        row.HighLimitText = high;

        await page.ApplyPointTransformCommand.ExecuteAsync(row);

        Assert.Equal(LangStrings.Get(errorKey), row.TransformError);
        Assert.Null(row.LowLimit);
    }

    [Fact]
    public void 位点位忽略上下限()
    {
        var row = SingleRow(CreatePage(new MonitorPointConfig { DataType = RegisterDataType.UInt16, BitIndex = 0, HighLimit = 0 }));

        row.Update(new PointValue(false, [1]));

        Assert.Null(row.HighLimit);
        Assert.False(row.IsOverLimit);
    }

    private static MonitorPointRow SingleRow(PlcMonitorViewModel page)
        => Assert.Single(Assert.Single(page.Groups).Points);

    private PlcMonitorViewModel CreatePage(MonitorPointConfig point)
    {
        var factory = new StubProtocolClientFactory();
        var dialog = new NullDialogService(confirm: true);
        var project = new PollerProject
        {
            Connections = [new ConnectionConfig { Name = _connection }],
            MonitorGroups = [new MonitorGroupConfig { ConnectionName = _connection, Points = [point] }],
        };
        return new PlcMonitorViewModel(factory, new PlcClientViewModel(factory, dialog, project), project, dialog);
    }
}
