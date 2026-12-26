namespace DevicePoller.Core.Polling;

/// <summary>把点位合并为尽量少的读请求</summary>
public static class PollPlanner
{
    // Modbus 协议单帧可读上限
    public const int MaxRegistersPerRequest = 125;
    public const int MaxBitsPerRequest = 2000;

    /// <summary>同从站同功能码、地址相邻（间隙不超过上限）的点位并为一块；单个点位不会被拆到两块</summary>
    public static IReadOnlyList<ReadBlock> Plan(IReadOnlyList<PollPointSpec> points, PollReadOptions options)
    {
        var order = Enumerable.Range(0, points.Count)
            .OrderBy(i => points[i].SlaveId)
            .ThenBy(i => points[i].FunctionCode)
            .ThenBy(i => points[i].Address);

        var blocks = new List<ReadBlock>();
        var indexes = new List<int>();
        var start = 0;
        var end = 0;
        foreach (var i in order)
        {
            var point = points[i];
            if (indexes.Count > 0)
            {
                var head = points[indexes[0]];
                var mergedEnd = Math.Max(end, point.Address + point.Width);
                var limit = point.IsBit ? MaxBitsPerRequest : MaxRegistersPerRequest;
                if (options.Merge
                    && point.SlaveId == head.SlaveId
                    && point.FunctionCode == head.FunctionCode
                    && point.Address <= end + Math.Max(0, options.MaxGap)
                    && mergedEnd - start <= limit)
                {
                    indexes.Add(i);
                    end = mergedEnd;
                    continue;
                }

                blocks.Add(new ReadBlock(head.SlaveId, head.FunctionCode, (ushort)start, (ushort)(end - start), indexes));
                indexes = [];
            }

            indexes.Add(i);
            start = point.Address;
            end = point.Address + point.Width;
        }

        if (indexes.Count > 0)
        {
            var head = points[indexes[0]];
            blocks.Add(new ReadBlock(head.SlaveId, head.FunctionCode, (ushort)start, (ushort)(end - start), indexes));
        }

        return blocks;
    }
}
