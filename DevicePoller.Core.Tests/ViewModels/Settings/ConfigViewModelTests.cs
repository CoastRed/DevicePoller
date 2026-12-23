using System.Globalization;
using DevicePoller.Core.Configuration;
using RentADeveloper.ResXLocalization;
using DevicePoller.Core.Tests.TestDoubles;
using DevicePoller.Services;
using Serilog.Core;
using Serilog.Events;
using Xunit;
using DevicePoller.ViewModels.Settings;

namespace DevicePoller.Core.Tests.ViewModels.Settings;

public sealed class ConfigViewModelTests
{
    [Fact]
    public void 配置页构造_恢复工程日志等级()
    {
        var project = new PollerProject();
        project.Log.MinimumLevel = "Warning";
        var levelSwitch = new LoggingLevelSwitch();
        var controller = new LoggingController(levelSwitch);

        var config = new ConfigViewModel(controller, project, new StubThemeService(), new StubUpdateService());

        Assert.Equal("Warning", config.LogLevel);
        Assert.Equal(LogEventLevel.Warning, levelSwitch.MinimumLevel);
    }

    [Fact]
    public void 配置页切换语言_立即应用并通知保存()
    {
        var originalCulture = Localizer.Current.CurrentCulture;
        var config = CreateConfig(new StubUpdateService());
        var changed = false;
        config.LanguageChanged += (_, _) => changed = true;

        try
        {
            config.SelectedLanguage = ConfigViewModel.LanguageOptions.Single(option => option.Code == "en");

            Assert.Equal(CultureInfo.GetCultureInfo("en"), Localizer.Current.CurrentCulture);
            Assert.True(changed);
        }
        finally
        {
            Localizer.Current.CurrentCulture = originalCulture;
        }
    }
    [Fact]
    public void 配置页切换日志等级_立即应用并通知保存()
    {
        var levelSwitch = new LoggingLevelSwitch();
        var config = new ConfigViewModel(new LoggingController(levelSwitch), new PollerProject(), new StubThemeService(), new StubUpdateService());
        var changed = false;
        config.LogLevelChanged += (_, _) => changed = true;

        config.LogLevel = "Error";

        Assert.Equal(LogEventLevel.Error, levelSwitch.MinimumLevel);
        Assert.True(changed);
        Assert.Contains("Error", ConfigViewModel.LogLevelOptions);
    }

    [Fact]
    public void 配置页版本_展示简洁版本与未检查说明()
    {
        var config = CreateConfig(new StubUpdateService());

        Assert.StartsWith("v", ConfigViewModel.AppVersion);
        Assert.Equal(UpdateState.NotChecked, config.UpdateStatus);
        Assert.Equal(DevicePoller.Localization.LangStrings.Get("Config_VersionUpdatePending"), config.VersionUpdateText);
        Assert.Equal(DevicePoller.Localization.LangStrings.Get("Config_VersionNotesEmpty"), config.VersionNotesText);
    }

    [Fact]
    public async Task 配置页检查更新_发现新版本时刷新状态与说明()
    {
        var stub = new StubUpdateService
        {
            CheckResult = new UpdateCheckResult(UpdateState.UpdateAvailable, "0.3.0", "- 修复串口", 25_000_000),
        };
        var config = CreateConfig(stub);

        var result = await config.CheckForUpdateAsync();

        Assert.Equal(UpdateState.UpdateAvailable, result.State);
        Assert.Equal(UpdateState.UpdateAvailable, config.UpdateStatus);
        Assert.True(config.CanDownloadUpdate);
        Assert.Equal("0.3.0", config.PendingUpdateVersion);
        Assert.Equal("- 修复串口", config.VersionNotesText);
        Assert.Contains("0.3.0", config.VersionUpdateText);
        Assert.Contains("23.8 MB", config.VersionUpdateText);
        Assert.Equal(1, stub.CheckCount);
    }

    [Fact]
    public async Task 配置页下载更新_汇报进度并在完成后可重启()
    {
        var stub = new StubUpdateService
        {
            CheckResult = new UpdateCheckResult(UpdateState.UpdateAvailable, "0.3.0"),
            DownloadProgress = [10, 50, 100],
        };
        var config = CreateConfig(stub);
        await config.CheckForUpdateAsync();

        await config.DownloadUpdateAsync();

        Assert.Equal(100, config.DownloadProgress);
        Assert.Equal(UpdateState.ReadyToRestart, config.UpdateStatus);
        Assert.True(config.CanRestartToUpdate);
        Assert.False(config.CanDownloadUpdate);
        Assert.False(config.IsDownloading);
    }

    [Fact]
    public async Task 配置页下载失败_进入失败状态并记录原因()
    {
        var stub = new StubUpdateService
        {
            CheckResult = new UpdateCheckResult(UpdateState.UpdateAvailable, "0.3.0"),
            DownloadError = new InvalidOperationException("网络不可用"),
        };
        var config = CreateConfig(stub);
        await config.CheckForUpdateAsync();

        await config.DownloadUpdateAsync();

        Assert.Equal(UpdateState.Failed, config.UpdateStatus);
        Assert.Equal("网络不可用", config.UpdateError);
        Assert.Contains("网络不可用", config.VersionUpdateText);
    }

    [Fact]
    public async Task 配置页重启更新_先执行清理钩子再重启()
    {
        var stub = new StubUpdateService { CheckResult = new UpdateCheckResult(UpdateState.ReadyToRestart, "0.3.0") };
        var config = CreateConfig(stub);
        await config.CheckForUpdateAsync();
        var cleaned = false;
        config.BeforeRestart = () =>
        {
            cleaned = true;
            return Task.CompletedTask;
        };

        await config.RestartToUpdateAsync();

        Assert.True(cleaned);
        Assert.Equal(1, stub.RestartCount);
    }

    [Fact]
    public async Task 配置页检查更新_已是最新或不支持时显示对应文案()
    {
        var upToDate = CreateConfig(new StubUpdateService());
        await upToDate.CheckForUpdateAsync();
        Assert.Equal(UpdateState.UpToDate, upToDate.UpdateStatus);
        Assert.Equal(DevicePoller.Localization.LangStrings.Get("Config_Update_UpToDate"), upToDate.VersionUpdateText);

        var unsupported = CreateConfig(new StubUpdateService { IsSupported = false });
        Assert.False(unsupported.IsUpdateSupported);
        Assert.Equal(UpdateState.NotSupported, unsupported.UpdateStatus);
        Assert.Equal(DevicePoller.Localization.LangStrings.Get("Config_Update_NotSupported"), unsupported.VersionUpdateText);
    }

    [Fact]
    public void 配置页自动检查开关_恢复工程设置并在变化时通知外壳()
    {
        var project = new PollerProject();
        project.Update.AutoCheckEnabled = false;
        var config = CreateConfig(new StubUpdateService(), project);
        Assert.False(config.IsAutoUpdateCheckEnabled);

        Assert.Equal(DevicePoller.Localization.LangStrings.Get("Config_Update_AutoCheckOff"), config.VersionUpdateText);

        var changed = false;
        config.AutoCheckChanged += (_, _) => changed = true;
        config.IsAutoUpdateCheckEnabled = true;

        Assert.True(changed);
        Assert.Equal(DevicePoller.Localization.LangStrings.Get("Config_VersionUpdatePending"), config.VersionUpdateText);
    }

    [Fact]
    public void 配置页hex开关_从工程恢复并在切换时通知保存()
    {
        var project = new PollerProject();
        project.Log.HexValuesEnabled = true;
        var config = CreateConfig(new StubUpdateService(), project);
        Assert.True(config.HexValuesEnabled);

        var changed = false;
        config.HexValuesEnabledChanged += (_, _) => changed = true;
        config.HexValuesEnabled = false;

        Assert.True(changed);
        Assert.False(config.HexValuesEnabled);
    }

    [Fact]
    public void 配置页打开日志目录_桌面平台可用()
    {
        var config = CreateConfig(new StubUpdateService());

        // 移动系统与浏览器的判定基于运行平台，测试无法切换，只覆盖当前桌面平台分支
        Assert.True(config.CanOpenLogDirectory);
    }

    private static ConfigViewModel CreateConfig(IUpdateService updateService, PollerProject? project = null)
        => new(new LoggingController(new LoggingLevelSwitch()), project ?? new PollerProject(), new StubThemeService(), updateService);
}