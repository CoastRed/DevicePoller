namespace DevicePoller.Services;

/// <summary>不支持自动更新时的空实现（非桌面入口或未注入 Velopack 实现）</summary>
public sealed class UnsupportedUpdateService : IUpdateService
{
    public bool IsSupported => false;

    public string? CurrentVersion => null;

    public Task<UpdateCheckResult> CheckAsync()
        => Task.FromResult(UpdateCheckResult.NotSupported);

    public Task DownloadAsync(Action<int>? progress = null, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public void ApplyAndRestart()
    {
    }
}