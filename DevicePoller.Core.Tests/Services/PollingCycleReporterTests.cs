using DevicePoller.Core.Tests.TestDoubles;
using DevicePoller.Services;
using Serilog;
using Serilog.Events;
using Xunit;

namespace DevicePoller.Core.Tests.Services;

public sealed class PollingCycleReporterTests
{
    private readonly CapturingSerilogSink sink = new();
    private readonly PollingCycleReporter reporter;

    public PollingCycleReporterTests()
    {
        var logger = new LoggerConfiguration().MinimumLevel.Verbose().WriteTo.Sink(sink).CreateLogger();
        reporter = new PollingCycleReporter(logger, "PLC-A");
    }

    [Fact]
    public void 正常周期只记录Debug摘要()
    {
        reporter.Report(10, 0, 5);
        reporter.Report(10, 0, 6);

        Assert.Equal(2, sink.Events.Count);
        Assert.All(sink.Events, logEvent => Assert.Equal(LogEventLevel.Debug, logEvent.Level));
        Assert.Contains("轮询周期", CapturingSerilogSink.Render(sink.Events[0]));
        Assert.Equal("PLC-A", CapturingSerilogSink.Property(sink.Events[0], "Connection"));
        Assert.Equal("10", CapturingSerilogSink.Property(sink.Events[0], "Total"));
    }

    [Fact]
    public void 失败出现时记录一次Warning_持续失败不重复()
    {
        reporter.Report(10, 0, 5);
        reporter.Report(10, 3, 7);
        reporter.Report(10, 4, 8);
        reporter.Report(10, 2, 6);

        var warning = Assert.Single(sink.Events, logEvent => logEvent.Level == LogEventLevel.Warning);
        Assert.Equal("3", CapturingSerilogSink.Property(warning, "Failed"));
        Assert.Equal("10", CapturingSerilogSink.Property(warning, "Total"));
    }

    [Fact]
    public void 恢复时记录Information_再次失败再次Warning()
    {
        reporter.Report(10, 1, 5);
        reporter.Report(10, 0, 5);
        reporter.Report(10, 1, 5);

        var recovered = Assert.Single(sink.Events, logEvent => logEvent.Level == LogEventLevel.Information);
        Assert.Contains("轮询恢复正常", CapturingSerilogSink.Render(recovered));
        Assert.Equal("PLC-A", CapturingSerilogSink.Property(recovered, "Connection"));
        Assert.Equal(2, sink.Events.Count(logEvent => logEvent.Level == LogEventLevel.Warning));
    }
}