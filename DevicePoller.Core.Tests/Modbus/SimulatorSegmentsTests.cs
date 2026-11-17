using DevicePoller.Core.Modbus;
using FmFunctionCode = FluentModbus.ModbusFunctionCode;
using Xunit;

namespace DevicePoller.Core.Tests.Modbus;

public sealed class SimulatorSegmentsTests
{
    [Fact]
    public void Merge_合并重叠与相邻并保持升序不相交()
    {
        var merged = SimulatorSegments.Merge(
        [
            new SegmentRange(20, 29),
            new SegmentRange(0, 4),
            new SegmentRange(10, 14),
            new SegmentRange(5, 9),
            new SegmentRange(15, 19),
        ]);

        var range = Assert.Single(merged);
        Assert.Equal(0, range.Start);
        Assert.Equal(29, range.End);
    }

    [Fact]
    public void Merge_不相交范围保持独立且升序()
    {
        var merged = SimulatorSegments.Merge(
        [
            new SegmentRange(100, 109),
            new SegmentRange(0, 9),
            new SegmentRange(50, 59),
        ]);

        Assert.Equal(3, merged.Count);
        Assert.Equal(0, merged[0].Start);
        Assert.Equal(50, merged[1].Start);
        Assert.Equal(100, merged[2].Start);
    }

    [Fact]
    public void Merge_相邻范围合并且远端范围独立()
    {
        var merged = SimulatorSegments.Merge(
        [
            new SegmentRange(0, 9),
            new SegmentRange(30, 39),
            new SegmentRange(10, 20),
        ]);

        Assert.Equal(2, merged.Count);
        Assert.Equal((ushort)20, merged[0].End);
        Assert.Equal((ushort)30, merged[1].Start);
        Assert.Equal((ushort)39, merged[1].End);
    }

    [Fact]
    public void Covers_与AnyOverlap_按包含判断()
    {
        var ranges = SimulatorSegments.Merge([new SegmentRange(10, 19)]);

        Assert.True(SimulatorSegments.Covers(ranges, new SegmentRange(10, 19)));
        Assert.True(SimulatorSegments.Covers(ranges, new SegmentRange(12, 15)));
        Assert.False(SimulatorSegments.Covers(ranges, new SegmentRange(15, 20)));
        Assert.True(SimulatorSegments.AnyOverlap(ranges, new SegmentRange(19, 25)));
        Assert.False(SimulatorSegments.AnyOverlap(ranges, new SegmentRange(20, 25)));
    }

    [Fact]
    public void IsValid_数量为0或越界时不合法()
    {
        Assert.False(SimulatorSegments.IsValid(0, 0));
        Assert.False(SimulatorSegments.IsValid(65530, 10));
        Assert.True(SimulatorSegments.IsValid(65530, 6));
    }
}
