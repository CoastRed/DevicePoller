namespace DevicePoller.Core.History;

/// <summary>一条曲线的数据：时间升序；数值 NaN 表示断点（读取失败或采集中断）</summary>
public sealed record TrendData(DateTime[] Times, double[] Values)
{
    private static readonly TimeSpan MinGap = TimeSpan.FromSeconds(2);

    public static TrendData Empty { get; } = new([], []);

    /// <summary>cursor 时刻及之前最近的采样值；早于首个采样或正处于断点时返回 null</summary>
    public double? ValueAt(DateTime cursor)
    {
        var index = Array.BinarySearch(Times, cursor);
        if (index < 0)
        {
            index = ~index - 1;
        }

        return index < 0 || double.IsNaN(Values[index]) ? null : Values[index];
    }

    /// <summary>相邻采样间隔远大于常见间隔处插入断点，避免把停止监控的时段连成直线</summary>
    public TrendData BreakGaps()
    {
        if (Times.Length < 3)
        {
            return this;
        }

        var intervals = new long[Times.Length - 1];
        for (var i = 0; i < intervals.Length; i++)
        {
            intervals[i] = (Times[i + 1] - Times[i]).Ticks;
        }

        Array.Sort(intervals);
        var limit = TimeSpan.FromTicks(Math.Max(intervals[intervals.Length / 2] * 10, MinGap.Ticks));
        var times = new List<DateTime>(Times.Length) { Times[0] };
        var values = new List<double>(Times.Length) { Values[0] };
        for (var i = 1; i < Times.Length; i++)
        {
            if (Times[i] - Times[i - 1] > limit)
            {
                times.Add(Times[i - 1] + TimeSpan.FromTicks((Times[i] - Times[i - 1]).Ticks / 2));
                values.Add(double.NaN);
            }

            times.Add(Times[i]);
            values.Add(Values[i]);
        }

        return new TrendData([.. times], [.. values]);
    }

    /// <summary>抽稀到约 maxPoints 个点：每段保留最小值与最大值，尖峰不会被抽掉；段内有断点时保留一个</summary>
    public TrendData Downsample(int maxPoints)
    {
        if (Times.Length <= maxPoints)
        {
            return this;
        }

        var bucket = (int)Math.Ceiling(Times.Length / (maxPoints / 2d));
        var times = new List<DateTime>(maxPoints + 8);
        var values = new List<double>(maxPoints + 8);
        for (var start = 0; start < Times.Length; start += bucket)
        {
            int min = -1, max = -1, gap = -1;
            for (var i = start; i < Math.Min(start + bucket, Times.Length); i++)
            {
                if (double.IsNaN(Values[i]))
                {
                    gap = i;
                    continue;
                }

                if (min < 0 || Values[i] < Values[min])
                {
                    min = i;
                }

                if (max < 0 || Values[i] > Values[max])
                {
                    max = i;
                }
            }

            foreach (var index in new[] { min, max, gap }.Where(static i => i >= 0).Distinct().Order())
            {
                times.Add(Times[index]);
                values.Add(Values[index]);
            }
        }

        return new TrendData([.. times], [.. values]);
    }
}
