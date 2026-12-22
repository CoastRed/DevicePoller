using Avalonia.Threading;
using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Modbus;
using System.Diagnostics;
using DevicePoller.Models;

namespace DevicePoller.Services;

/// <summary>单点位一轮读取结果：成功携带解码行，失败携带错误消息</summary>
internal sealed record PollingPointUpdate<TPoint>(TPoint Point, RegisterRow? Result, bool IsFailed, string? ErrorMessage)
    where TPoint : class;

/// <summary>通用轮询循环执行器：按周期快照逐点读取，单点失败不影响其他点，结果统一调度回 UI 线程；reporter 可选，用于每周期日志摘要</summary>
internal static class PollingLoopRunner
{
    /// <summary>运行轮询循环；applyUpdates 在 UI 线程执行，接收本轮全部结果、时间戳与耗时；reporter 在后台线程按周期上报日志</summary>
    public static async Task RunAsync<TPoint>(
        int intervalMs,
        CancellationToken cancellationToken,
        Func<IProtocolClient?> clientProvider,
        Func<TPoint[]> snapshotProvider,
        Func<IProtocolClient, TPoint, Task<RegisterRow>> readPoint,
        Action<IReadOnlyList<PollingPointUpdate<TPoint>>, string, long> applyUpdates,
        PollingCycleReporter? reporter = null)
        where TPoint : class
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(intervalMs));
        while (await timer.WaitForNextTickAsync(cancellationToken))
        {
            var stopwatch = Stopwatch.StartNew();
            var client = clientProvider();
            if (client is null)
            {
                continue;
            }

            var snapshot = snapshotProvider();
            var updates = new List<PollingPointUpdate<TPoint>>();
            foreach (var point in snapshot)
            {
                try
                {
                    updates.Add(new PollingPointUpdate<TPoint>(point, await readPoint(client, point), false, null));
                }
                catch (Exception ex)
                {
                    // 单点位本轮读取失败不影响其他点位，失败原因随结果带回 UI
                    updates.Add(new PollingPointUpdate<TPoint>(point, null, true, ex.Message));
                }
            }

            var elapsed = stopwatch.ElapsedMilliseconds;
            var timestamp = DateTime.Now.ToString("HH:mm:ss.fff");
            reporter?.Report(snapshot.Length, updates.Count(static update => update.IsFailed), elapsed);
            Dispatcher.UIThread.Post(() => applyUpdates(updates, timestamp, elapsed));
        }
    }
}