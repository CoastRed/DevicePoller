using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DevicePoller.Services;
using Velopack;
using Velopack.Sources;

namespace DevicePoller.Desktop.Services;

/// <summary>基于 Velopack 的自动更新实现：更新源为本仓库「最新版 Release」的下载直链</summary>
public sealed class VelopackUpdateService : IUpdateService
{
    /// <summary>
    /// 本仓库最新版 Release 的下载直链：按固定地址读取 releases.{channel}.json 与包文件，
    /// 不经过 GitHub REST API，不受匿名 API 每小时 60 次限频影响；草稿与预发布版不会被 latest 指向。
    /// 直链按匿名访问，仓库必须公开，私有仓库会返回 404
    /// </summary>
    public const string ReleasesDownloadUrl = "https://github.com/CoastRed/DevicePoller/releases/latest/download/";

    private static readonly TimeSpan CheckTimeout = TimeSpan.FromSeconds(10);

    private readonly UpdateManager _manager = new(new SimpleWebSource(ReleasesDownloadUrl));
    private UpdateInfo? _pending;

    public bool IsSupported => _manager.IsInstalled;

    public string? CurrentVersion => _manager.IsInstalled ? _manager.CurrentVersion?.ToString() : null;

    public async Task<UpdateCheckResult> CheckAsync()
    {
        if (!_manager.IsInstalled)
        {
            return UpdateCheckResult.NotSupported;
        }

        try
        {
            // 上次会话已下载完成但未重启的情况，直接提示重启
            if (_manager.UpdatePendingRestart is { } pending)
            {
                _pending = null;
                return new UpdateCheckResult(UpdateState.ReadyToRestart, pending.Version.ToString());
            }

            var info = await _manager.CheckForUpdatesAsync().WaitAsync(CheckTimeout).ConfigureAwait(false);
            if (info is null)
            {
                return UpdateCheckResult.UpToDate;
            }

            _pending = info;
            var target = info.TargetFullRelease;
            return new UpdateCheckResult(
                UpdateState.UpdateAvailable,
                target.Version.ToString(),
                target.NotesMarkdown ?? string.Empty,
                target.Size);
        }
        catch (Exception exception)
        {
            return new UpdateCheckResult(UpdateState.Failed, Error: exception.Message);
        }
    }

    public async Task DownloadAsync(Action<int>? progress = null, CancellationToken cancellationToken = default)
    {
        if (_pending is null)
        {
            throw new InvalidOperationException("尚未发现可下载的更新");
        }

        await _manager.DownloadUpdatesAsync(_pending, progress, cancellationToken).ConfigureAwait(false);
    }

    public void ApplyAndRestart()
    {
        var toApply = _pending ?? _manager.UpdatePendingRestart;
        _manager.ApplyUpdatesAndRestart(toApply, Environment.GetCommandLineArgs().Skip(1).ToArray());
    }
}