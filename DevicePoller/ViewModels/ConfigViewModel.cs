using CommunityToolkit.Mvvm.ComponentModel;
using DevicePoller.Core.Configuration;
using DevicePoller.Services;
using DevicePoller.Localization;

namespace DevicePoller.ViewModels;

/// <summary>应用配置页：日志等级与版本信息</summary>
public sealed partial class ConfigViewModel : LocalizationAwareViewModelBase
{
    #region 字段与构造

    private readonly LoggingController _loggingController;

    /// <summary>日志等级变化后触发，由外壳负责持久化工程</summary>
    public event EventHandler? LogLevelChanged;

    public ConfigViewModel(LoggingController loggingController, PollerProject project)
    {
        _loggingController = loggingController;
        LogLevel = project.Log.MinimumLevel;
        _loggingController.Apply(LogLevel);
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
        => Strings.Get("Config_VersionUpdatePending");

    /// <summary>版本更新说明占位文案</summary>
    public string VersionNotesText
        => Strings.Get("Config_VersionNotesEmpty");

    #endregion
}