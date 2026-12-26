using System.Diagnostics;
using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Client;

namespace DevicePoller.Core.Polling;

/// <summary>单点位一轮读取结果：Error 为 null 表示成功</summary>
public sealed record PollResult<TPoint, TValue>(TPoint Point, TValue? Value, Exception? Error)
    where TValue : class;

/// <summary>轮询循环：按周期对点位快照逐点读取，按失败类型决定是否继续本轮</summary>
public static class PollingLoop
{
    /// <summary>
    /// 运行到取消为止（取消时正常返回）。onCycle 经 post 投递（界面层传调度器），执行前再查一次取消，
    /// 避免停止后旧结果覆盖状态；report 在后台线程按周期上报点位数、失败数与耗时
    /// </summary>
    public static async Task RunAsync<TPoint, TValue>(
        int intervalMs,
        IProtocolClient client,
        Func<TPoint[]> snapshotProvider,
        Func<TPoint, byte> slaveIdOf,
        Func<IProtocolClient, TPoint, Task<TValue>> readPoint,
        Action<IReadOnlyList<PollResult<TPoint, TValue>>, long> onCycle,
        Action<Action> post,
        CancellationToken cancellationToken,
        Action<int, int, long>? report = null)
        where TValue : class
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(intervalMs));
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                var stopwatch = Stopwatch.StartNew();
                var results = await RunCycleAsync(client, snapshotProvider(), slaveIdOf, readPoint, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                var elapsed = stopwatch.ElapsedMilliseconds;
                report?.Invoke(results.Count, results.Count(static result => result.Error is not null), elapsed);
                post(() =>
                {
                    if (!cancellationToken.IsCancellationRequested)
                    {
                        onCycle(results, elapsed);
                    }
                });
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // 停止轮询
        }
    }

    /// <summary>
    /// 执行一轮读取：超时跳过同一从站的剩余点位（其它从站不受影响），连接不可用则放弃本轮
    /// </summary>
    public static async Task<IReadOnlyList<PollResult<TPoint, TValue>>> RunCycleAsync<TPoint, TValue>(
        IProtocolClient client,
        TPoint[] points,
        Func<TPoint, byte> slaveIdOf,
        Func<IProtocolClient, TPoint, Task<TValue>> readPoint,
        CancellationToken cancellationToken)
        where TValue : class
    {
        var results = new List<PollResult<TPoint, TValue>>(points.Length);
        var silentSlaves = new Dictionary<byte, Exception>();
        Exception? channelError = null;
        foreach (var point in points)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var slaveId = slaveIdOf(point);
            if ((channelError ?? silentSlaves.GetValueOrDefault(slaveId)) is { } skipped)
            {
                results.Add(new PollResult<TPoint, TValue>(point, null, skipped));
                continue;
            }

            try
            {
                results.Add(new PollResult<TPoint, TValue>(point, await readPoint(client, point), null));
            }
            catch (Exception ex)
            {
                results.Add(new PollResult<TPoint, TValue>(point, null, ex));
                var kind = CommunicationFailure.Classify(ex);
                // 超时后连接已不可用说明是建连失败，其它从站同样无法访问
                if (kind == CommunicationFailureKind.Channel || (kind == CommunicationFailureKind.Timeout && !client.IsConnected))
                {
                    channelError = ex;
                }
                else if (kind == CommunicationFailureKind.Timeout)
                {
                    silentSlaves[slaveId] = ex;
                }
            }
        }

        return results;
    }
}
