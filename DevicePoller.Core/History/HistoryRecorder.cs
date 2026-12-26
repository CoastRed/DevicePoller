using System.Threading.Channels;
using Microsoft.Extensions.Logging;

namespace DevicePoller.Core.History;

/// <summary>
/// 录制后台写入：轮询线程只入队，写入线程批量落库并定期清理。
/// 队列有界，写盘跟不上时丢弃新批次并记日志，不拖慢轮询、不无限占用内存
/// </summary>
public sealed class HistoryRecorder : IDisposable
{
    #region 字段与构造

    private const int DefaultCapacity = 1000;
    private static readonly TimeSpan PruneInterval = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(2);

    private readonly IHistoryStore _store;
    private readonly ILogger _logger;
    private readonly Channel<(IReadOnlyList<HistorySample>? Samples, TaskCompletionSource? Flushed)> _queue;
    private readonly Task _writer;
    private long _dropped;
    private DateTimeOffset _nextPrune = DateTimeOffset.MinValue;

    public HistoryRecorder(IHistoryStore store, ILogger logger, int capacity = DefaultCapacity)
    {
        _store = store;
        _logger = logger;
        _queue = Channel.CreateBounded<(IReadOnlyList<HistorySample>?, TaskCompletionSource?)>(
            new BoundedChannelOptions(capacity) { SingleReader = true });
        _writer = Task.Run(WriteLoopAsync);
    }

    #endregion

    #region 配置与入队

    public TimeSpan Retention { get; set; } = TimeSpan.FromDays(7);

    public long MaxBytes { get; set; } = 500L * 1024 * 1024;

    /// <summary>因队列已满而丢弃的采样数</summary>
    public long DroppedSamples => Interlocked.Read(ref _dropped);

    public void Record(IReadOnlyList<HistorySample> samples)
    {
        if (samples.Count == 0 || _queue.Writer.TryWrite((samples, null)))
        {
            return;
        }

        var total = Interlocked.Add(ref _dropped, samples.Count);
        // 持续积压时不逐批刷屏
        if (total == samples.Count || total / 1000 != (total - samples.Count) / 1000)
        {
            _logger.LogWarning("历史记录队列已满，已累计丢弃 {Dropped} 条采样", total);
        }
    }

    /// <summary>等待此前入队的采样全部落库</summary>
    public async Task FlushAsync()
    {
        var flushed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            await _queue.Writer.WriteAsync((null, flushed));
        }
        catch (ChannelClosedException)
        {
            return;
        }

        await flushed.Task;
    }

    /// <summary>按时间段读取已落库的采样</summary>
    public IEnumerable<HistorySample> Query(DateTimeOffset from, DateTimeOffset to) => _store.Query(from, to);

    #endregion

    #region 写入循环

    private async Task WriteLoopAsync()
    {
        // 启动时先清理一次过期数据，不必等到下次录制
        Prune();
        var batch = new List<HistorySample>();
        var waiting = new List<TaskCompletionSource>();
        while (await _queue.Reader.WaitToReadAsync())
        {
            while (_queue.Reader.TryRead(out var item))
            {
                if (item.Samples is not null)
                {
                    batch.AddRange(item.Samples);
                }
                else
                {
                    waiting.Add(item.Flushed!);
                }
            }

            if (batch.Count > 0)
            {
                try
                {
                    _store.Append(batch);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "写入历史记录失败，丢失 {Count} 条采样", batch.Count);
                }

                batch.Clear();
                if (DateTimeOffset.UtcNow >= _nextPrune)
                {
                    Prune();
                }
            }

            waiting.ForEach(static item => item.TrySetResult());
            waiting.Clear();
        }
    }

    private void Prune()
    {
        _nextPrune = DateTimeOffset.UtcNow + PruneInterval;
        try
        {
            _store.Prune(DateTimeOffset.UtcNow, Retention, MaxBytes);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "清理历史记录失败");
        }
    }

    public void Dispose()
    {
        if (_queue.Writer.TryComplete() && _writer.Wait(ShutdownTimeout))
        {
            _store.Dispose();
        }
    }

    #endregion
}
