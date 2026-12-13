using CommunityToolkit.Mvvm.ComponentModel;
using DevicePoller.Core.Configuration;
using DevicePoller.Services;
using DevicePoller.Localization;
using RentADeveloper.ResXLocalization;
using System.Globalization;
using DevicePoller.ViewModels.Base;

namespace DevicePoller.ViewModels.Settings;

/// <summary>应用配置页：主题、界面语言、日志等级与版本信息</summary>
public sealed partial class ConfigViewModel : LocalizationAwareViewModelBase
{
    #region 字段与构造

    private readonly LoggingController _loggingController;
    private readonly IThemeService _themeService;

    /// <summary>日志等级变化后触发，由外壳负责持久化工程</summary>
    public event EventHandler? LogLevelChanged;

    /// <summary>界面语言变化后触发，由外壳负责持久化工程</summary>
    public event EventHandler? LanguageChanged;

    /// <summary>主题设置变化后触发，由外壳负责持久化工程</summary>
    public event EventHandler? ThemeChanged;

    public ConfigViewModel(LoggingController loggingController, PollerProject project, IThemeService themeService)
    {
        _loggingController = loggingController;
        _themeService = themeService;
        LogLevel = project.Log.MinimumLevel;
        _loggingController.Apply(LogLevel);
        SelectedLanguage = LanguageOptions.FirstOrDefault(option => option.Code == project.Language) ?? LanguageOptions[0];
        Theme = project.Theme.Name;
        ThemeOptions = [.. themeService.AvailableThemes];
    }

    #endregion

    #region 可观察属性与静态选项

    [ObservableProperty]
    public partial string LogLevel { get; set; }

    partial void OnLogLevelChanged(string value)
    {
        _loggingController.Apply(value);
        LogLevelChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>界面语言选项</summary>
    public sealed record LanguageOption(string Code, string DisplayName);

    /// <summary>ComboBox 选项：界面语言</summary>
    public static LanguageOption[] LanguageOptions { get; } =
    [
        new(string.Empty, "中文"),
        new("en", "English"),
    ];

    /// <summary>当前界面语言</summary>
    [ObservableProperty]
    public partial LanguageOption SelectedLanguage { get; set; }

    partial void OnSelectedLanguageChanged(LanguageOption value)
    {
        if (value is null)
        {
            return;
        }

        Localizer.Current.CurrentCulture = value.Code.Length == 0
            ? CultureInfo.InvariantCulture
            : CultureInfo.GetCultureInfo(value.Code);
        LanguageChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>ComboBox 选项：日志等级</summary>
    public static string[] LogLevelOptions { get; } = LoggingController.LevelOptions;

    [ObservableProperty]
    public partial string Theme { get; set; }

    partial void OnThemeChanged(string value)
    {
        _themeService.Apply(value);
        ThemeChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>ComboBox 选项：主题名（来自主题服务注册表，新增主题自动出现）</summary>
    public string[] ThemeOptions { get; }

    /// <summary>简洁版本号（抽屉底部与配置页共用）</summary>
    public static string AppVersion
        => "v" + (typeof(ConfigViewModel).Assembly.GetName().Version?.ToString(3) ?? "-");

    /// <summary>语言热切换后刷新版本说明占位文案</summary>
    protected override void OnCultureChangedCore()
    {
        OnPropertyChanged(nameof(VersionUpdateText));
        OnPropertyChanged(nameof(VersionNotesText));
    }

    /// <summary>版本更新占位文案（真实更新检查后续实现）</summary>
    public string VersionUpdateText
        => LangStrings.Get("Config_VersionUpdatePending");

    /// <summary>版本更新说明占位文案</summary>
    public string VersionNotesText
        => LangStrings.Get("Config_VersionNotesEmpty");

    #endregion
}