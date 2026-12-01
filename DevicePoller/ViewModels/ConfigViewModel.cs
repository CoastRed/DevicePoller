using CommunityToolkit.Mvvm.ComponentModel;
using DevicePoller.Core.Configuration;
using DevicePoller.Services;
using DevicePoller.Localization;

namespace DevicePoller.ViewModels;

/// <summary>应用配置页：主题、日志等级与版本信息</summary>
public sealed partial class ConfigViewModel : ViewModelBase
{
    #region 字段与构造

    private readonly LoggingController _loggingController;
    private readonly IThemeService _themeService;

    /// <summary>日志等级变化后触发，由外壳负责持久化工程</summary>
    public event EventHandler? LogLevelChanged;

    /// <summary>主题设置变化后触发，由外壳负责持久化工程</summary>
    public event EventHandler? ThemeChanged;

    public ConfigViewModel(LoggingController loggingController, PollerProject project, IThemeService themeService)
    {
        _loggingController = loggingController;
        _themeService = themeService;
        LogLevel = project.Log.MinimumLevel;
        _loggingController.Apply(LogLevel);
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

    /// <summary>版本更新占位文案（真实更新检查后续实现）</summary>
    public string VersionUpdateText
        => Strings.Get("Config_VersionUpdatePending");

    /// <summary>版本更新说明占位文案</summary>
    public string VersionNotesText
        => Strings.Get("Config_VersionNotesEmpty");

    #endregion
}