namespace DevicePoller.Core.History;

/// <summary>历史数据存储；与工程库分开（工程库每次保存整体覆盖）</summary>
public interface IHistoryStore : IDisposable
{
    void Append(IReadOnlyList<HistorySample> samples);

    /// <summary>按时间先后返回 [from, to] 内的采样；边读边返回，不整体载入内存</summary>
    IEnumerable<HistorySample> Query(DateTimeOffset from, DateTimeOffset to);

    /// <summary>删除超过保留期的采样；仍超出容量上限时从最早的开始删</summary>
    void Prune(DateTimeOffset now, TimeSpan retention, long maxBytes);
}
