using DevicePoller.Core.Modbus;
using DevicePoller.Core.Polling;
using Xunit;

namespace DevicePoller.Core.Tests.Polling;

/// <summary>读取规划：连续点位合并、按协议上限分块、多寄存器值不跨块</summary>
public sealed class PollPlannerTests
{
    private static PollPointSpec Register(int address, RegisterDataType type = RegisterDataType.Int16, byte slave = 1,
        ModbusFunctionCode code = ModbusFunctionCode.ReadHoldingRegisters)
        => new(slave, code, (ushort)address, type);

    private static (int Start, int Count, int[] Points)[] Plan(PollPointSpec[] points, PollReadOptions? options = null)
        => PollPlanner.Plan(points, options ?? new PollReadOptions())
            .Select(b => ((int)b.Start, (int)b.Count, b.PointIndexes.ToArray()))
            .ToArray();

    [Fact]
    public void 连续寄存器合并为一个请求()
    {
        var block = Assert.Single(Plan([.. Enumerable.Range(0, 100).Select(i => Register(i))]));

        Assert.Equal((0, 100), (block.Start, block.Count));
        Assert.Equal(Enumerable.Range(0, 100), block.Points);
    }

    [Fact]
    public void 超过单帧上限时分块_寄存器125_位2000()
    {
        var registers = Plan([.. Enumerable.Range(0, 130).Select(i => Register(i))]);
        var bits = Plan([.. Enumerable.Range(0, 2001).Select(i => Register(i, RegisterDataType.Bool, code: ModbusFunctionCode.ReadCoils))]);

        Assert.Equal([(0, 125), (125, 5)], registers.Select(b => (b.Start, b.Count)));
        Assert.Equal([(0, 2000), (2000, 1)], bits.Select(b => (b.Start, b.Count)));
    }

    [Fact]
    public void 多寄存器值不跨块()
    {
        // 31 个 64 位值占 124 个寄存器，第 32 个放不下，整体进下一块
        var blocks = Plan([.. Enumerable.Range(0, 32).Select(i => Register(i * 4, RegisterDataType.Float64))]);

        Assert.Equal([(0, 124), (124, 4)], blocks.Select(b => (b.Start, b.Count)));
    }

    [Fact]
    public void 同地址不同类型与乱序输入取并集()
    {
        var block = Assert.Single(Plan([Register(2), Register(0, RegisterDataType.Int32), Register(0)]));

        Assert.Equal((0, 3), (block.Start, block.Count));
        Assert.Equal([0, 1, 2], block.Points.Order());
    }

    [Fact]
    public void 从站或功能码不同时不合并()
    {
        var blocks = Plan(
        [
            Register(0),
            Register(1, slave: 2),
            Register(2, code: ModbusFunctionCode.ReadInputRegisters),
        ]);

        Assert.Equal(3, blocks.Length);
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(3, 1)]
    public void 地址不连续时按允许间隙决定是否合并(int maxGap, int expectedBlocks)
    {
        var blocks = Plan([Register(0), Register(4)], new PollReadOptions(MaxGap: maxGap));

        Assert.Equal(expectedBlocks, blocks.Length);
    }

    [Fact]
    public void 关闭合并时每个点位一个请求()
    {
        var blocks = Plan([Register(0), Register(1), Register(0)], new PollReadOptions(Merge: false));

        Assert.Equal(3, blocks.Length);
    }
}
