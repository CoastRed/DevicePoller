namespace DevicePoller.Core.Polling;

/// <summary>读取合并选项（按连接配置）</summary>
/// <param name="Merge">是否合并相邻点位</param>
/// <param name="MaxGap">合并时允许跨过的未配置地址数，0 表示只合并连续地址</param>
public sealed record PollReadOptions(bool Merge = true, int MaxGap = 0);
