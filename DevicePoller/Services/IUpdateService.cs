namespace DevicePoller.Services;

/// <summary>自动更新状态</summary>
public enum UpdateState
{
    /// <summary>当前运行方式不支持自动更新（开发运行或旧版绿色包）</summary>
    NotSupported,

    /// <summary>尚未检查</summary>
    NotChecked,

    /// <summary>正在检查</summary>
    Checking,

    /// <summary>已是最新版本</summary>
    UpToDate,

    /// <summary>发现新版本，等待下载</summary>
    UpdateAvailable,

    /// <summary>正在下载</summary>
    Downloading,

    /// <summary>下载完成，等待重启应用</summary>
    ReadyToRestart,

    /// <summary>检查或下载失败</summary>
    Failed,
}

/// <summary>一次更新检查的结果</summary>
/// <param name="State">检查后的状态</param>
/// <param name="Version">新版本号；无新版本时为 null</param>
/// <param name="NotesMarkdown">新版本的更新说明（Markdown 原文）</param>
/// <param name="SizeBytes">待下载包的大小（字节）</param>
/// <param name="Error">失败原因</param>
public sealed record UpdateCheckResult(
    UpdateState State,
    string? Version = null,
    string NotesMarkdown = "",
    long SizeBytes = 0,
    string? Error = null)
{
    /// <summary>当前运行方式不支持自动更新</summary>
    public static readonly UpdateCheckResult NotSupported = new(UpdateState.NotSupported);

    /// <summary>已是最新版本</summary>
    public static readonly UpdateCheckResult UpToDate = new(UpdateState.UpToDate);

    /// <summary>待下载包大小的展示文本（如 24.4 MB）</summary>
    public string SizeText => SizeBytes <= 0 ? "-" : $"{SizeBytes / 1048576.0:F1} MB";
}

/// <summary>应用自动更新服务（桌面端由 Velopack 实现，其他平台回退为不支持）</summary>
public interface IUpdateService
{
    /// <summary>当前是否以支持自动更新的方式运行</summary>
    bool IsSupported { get; }

    /// <summary>当前已安装版本；不支持时为 null</summary>
    string? CurrentVersion { get; }

    /// <summary>检查更新；若上次已下载待重启的更新则直接返回 ReadyToRestart</summary>
    Task<UpdateCheckResult> CheckAsync();

    /// <summary>下载已发现的新版本到本地暂存（不重启）；进度回调范围为 0-100</summary>
    Task DownloadAsync(Action<int>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>应用已下载的更新并重启应用；调用前应完成退出清理</summary>
    void ApplyAndRestart();
}