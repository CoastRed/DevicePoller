using DevicePoller.Services;

namespace DevicePoller.Core.Tests.TestDoubles;

/// <summary>更新服务桩：按预设结果返回检查结果，记录进度回调、下载与重启调用次数</summary>
public sealed class StubUpdateService : IUpdateService
{
    public UpdateCheckResult CheckResult { get; set; } = UpdateCheckResult.UpToDate;

    public bool IsSupported { get; set; } = true;

    public string? CurrentVersion => IsSupported ? "0.2.0" : null;

    /// <summary>下载时依次汇报的进度；null 表示不汇报</summary>
    public int[]? DownloadProgress { get; set; }

    /// <summary>下载时抛出的异常；null 表示下载成功</summary>
    public Exception? DownloadError { get; set; }

    public int CheckCount { get; private set; }

    public int DownloadCount { get; private set; }

    public int RestartCount { get; private set; }

    public Task<UpdateCheckResult> CheckAsync()
    {
        CheckCount++;
        return Task.FromResult(CheckResult);
    }

    public Task DownloadAsync(Action<int>? progress = null, CancellationToken cancellationToken = default)
    {
        DownloadCount++;
        if (DownloadError is not null)
        {
            throw DownloadError;
        }

        if (DownloadProgress is not null)
        {
            foreach (var value in DownloadProgress)
            {
                progress?.Invoke(value);
            }
        }

        return Task.CompletedTask;
    }

    public void ApplyAndRestart() => RestartCount++;
}