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

        var config = new ConfigViewModel(controller, project, new StubThemeService());

        Assert.Equal("Warning", config.LogLevel);
        Assert.Equal(LogEventLevel.Warning, levelSwitch.MinimumLevel);
    }

    [Fact]
    public void 配置页切换语言_立即应用并通知保存()
    {
        var originalCulture = Localizer.Current.CurrentCulture;
        var config = new ConfigViewModel(new LoggingController(new LoggingLevelSwitch()), new PollerProject(), new StubThemeService());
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
        var config = new ConfigViewModel(new LoggingController(levelSwitch), new PollerProject(), new StubThemeService());
        var changed = false;
        config.LogLevelChanged += (_, _) => changed = true;

        config.LogLevel = "Error";

        Assert.Equal(LogEventLevel.Error, levelSwitch.MinimumLevel);
        Assert.True(changed);
        Assert.Contains("Error", ConfigViewModel.LogLevelOptions);
    }

    [Fact]
    public void 配置页版本_展示简洁版本与占位说明()
    {
        var config = new ConfigViewModel(new LoggingController(new LoggingLevelSwitch()), new PollerProject(), new StubThemeService());

        Assert.StartsWith("v", ConfigViewModel.AppVersion);
        Assert.Equal(DevicePoller.Localization.LangStrings.Get("Config_VersionUpdatePending"), config.VersionUpdateText);
        Assert.Equal(DevicePoller.Localization.LangStrings.Get("Config_VersionNotesEmpty"), config.VersionNotesText);
    }
}
