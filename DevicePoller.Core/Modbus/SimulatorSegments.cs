namespace DevicePoller.Core.Modbus;

/// <summary>数据区段地址范围（End 为包含在内）</summary>
public readonly record struct SegmentRange(ushort Start, ushort End)
{
    /// <summary>按起始地址与数量构造范围（数量 ≥ 1）</summary>
    public static SegmentRange FromCount(ushort start, ushort count)
        => new(start, (ushort)(start + count - 1));

    /// <summary>包含的地址数量</summary>
    public ushort Count => (ushort)(End - Start + 1);
}

/// <summary>数据区段范围运算（合并 / 覆盖判断 / 重叠判断）</summary>
public static class SimulatorSegments
{
    /// <summary>起始与数量是否合法（数量 ≥ 1，不越界 16 位地址空间）</summary>
    public static bool IsValid(ushort start, ushort count)
        => count >= 1 && start <= ushort.MaxValue && ushort.MaxValue - start >= count - 1;

    /// <summary>两个范围是否重叠</summary>
    public static bool Overlaps(in SegmentRange a, in SegmentRange b)
        => a.Start <= b.End && b.Start <= a.End;

    /// <summary>候选范围是否与已有范围中的任一个重叠</summary>
    public static bool AnyOverlap(IEnumerable<SegmentRange> ranges, SegmentRange candidate)
        => ranges.Any(r => Overlaps(r, candidate));

    /// <summary>已合并（有序且不相交）的范围集合是否完整覆盖目标范围</summary>
    public static bool Covers(IEnumerable<SegmentRange> mergedRanges, SegmentRange target)
        => mergedRanges.Any(r => r.Start <= target.Start && r.End >= target.End);

    /// <summary>合并重叠与相邻的范围，返回按起始地址升序、互不相交的结果</summary>
    public static List<SegmentRange> Merge(IEnumerable<SegmentRange> ranges)
    {
        var merged = new List<SegmentRange>();
        foreach (var range in ranges.OrderBy(r => r.Start))
        {
            if (merged.Count > 0)
            {
                var last = merged[^1];
                if (Overlaps(last, range) || (range.Start > 0 && last.End >= range.Start - 1))
                {
                    if (range.End > last.End)
                    {
                        merged[^1] = last with { End = range.End };
                    }

                    continue;
                }
            }

            merged.Add(range);
        }

        return merged;
    }
}
