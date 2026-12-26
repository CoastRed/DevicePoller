using DevicePoller.Core.History;
using Xunit;

namespace DevicePoller.Core.Tests.History;

public sealed class TrendDataTests
{
    private static readonly DateTime Start = new(2026, 12, 26, 8, 0, 0);

    [Fact]
    public void 缓冲_超出容量丢最早()
    {
        var buffer = new TrendBuffer(3);
        for (var i = 0; i < 5; i++)
        {
            buffer.Add(Start.AddSeconds(i), i);
        }

        Assert.Equal([2d, 3d, 4d], buffer.Snapshot().Values);
    }

    [Theory]
    [InlineData(-1, null)]
    [InlineData(0, 10d)]
    [InlineData(1.5, 20d)]
    [InlineData(2.5, null)]
    [InlineData(99, 40d)]
    public void 游标取值_取该时刻及之前最近的采样(double seconds, double? expected)
    {
        var data = new TrendData(
            [Start, Start.AddSeconds(1), Start.AddSeconds(2), Start.AddSeconds(3)],
            [10, 20, double.NaN, 40]);

        Assert.Equal(expected, data.ValueAt(Start.AddSeconds(seconds)));
    }

    [Fact]
    public void 采集中断处插入断点()
    {
        var data = new TrendData(
            [Start, Start.AddSeconds(1), Start.AddSeconds(2), Start.AddMinutes(5), Start.AddMinutes(5).AddSeconds(1)],
            [1, 2, 3, 4, 5]);

        var broken = data.BreakGaps();

        Assert.Equal(6, broken.Values.Length);
        Assert.True(double.IsNaN(broken.Values[3]));
        Assert.Equal(broken.Times.Order(), broken.Times);
    }

    [Fact]
    public void 抽稀_点数受限且保留尖峰与断点()
    {
        var values = Enumerable.Range(0, 100_000).Select(i => (double)(i % 100)).ToArray();
        values[54_321] = 9999;
        values[70_000] = double.NaN;
        var data = new TrendData([.. values.Select((_, i) => Start.AddSeconds(i))], values);

        var result = data.Downsample(2000);

        Assert.InRange(result.Values.Length, 1000, 2010);
        Assert.Contains(9999d, result.Values);
        Assert.Contains(result.Values, double.IsNaN);
        Assert.Equal(result.Times.Order(), result.Times);
    }
}
