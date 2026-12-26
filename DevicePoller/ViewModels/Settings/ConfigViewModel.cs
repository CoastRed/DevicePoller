using System.Diagnostics;
using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Configuration;
using DevicePoller.Services;
using DevicePoller.Localization;
using RentADeveloper.ResXLocalization;
using System.Globalization;
using DevicePoller.ViewModels.Base;

namespace DevicePoller.ViewModels.Settings;

/// <summary>应用配置页：主题、界面语言、日志等级与通讯 hex 开关、版本信息与自动更新</summary>
public sealed partial class ConfigViewModel : LocalizationAwareViewModelBase
{
    #region 字段与构造

    private readonly LoggingController _loggingController;
    private readonly IThemeService _themeService;
    private readonly IUpdateService _updateService;
    private readonly IDialogService? _dialogService;

    /// <summary>日志等级变化后触发，由外壳负责持久化工程</summary>
    public event EventHandler? LogLevelChanged;

    /// <summary>通讯日志 hex 开关变化后触发，由外壳负责持久化工程（重启后生效）</summary>
    public event EventHandler? HexValuesEnabledChanged;

    /// <summary>界面语言变化后触发，由外壳负责持久化工程</summary>
    public event EventHandler? LanguageChanged;

    /// <summary>主题设置变化后触发，由外壳负责持久化工程</summary>
    public event EventHandler? ThemeChanged;

    public ConfigViewModel(
        LoggingController loggingController,
        PollerProject project,
        IThemeService themeService,
        IUpdateService updateService,
        IDialogService? dialogService = null)
    {
        _dialogService = dialogService;
        _loggingController = loggingController;
        _themeService = themeService;
        _updateService = updateService;
        LogLevel = project.Log.MinimumLevel;
        _loggingController.Apply(LogLevel);
        HexValuesEnabled = project.Log.HexValuesEnabled;
        SelectedLanguage = LanguageOptions.FirstOrDefault(option => option.Code == project.Language) ?? LanguageOptions[0];
        Theme = project.Theme.Name;
        ThemeOptions = [.. themeService.AvailableThemes];
        IsAutoUpdateCheckEnabled = project.Update.AutoCheckEnabled;
        IsUpdateSupported = updateService.IsSupported;
        UpdateStatus = updateService.IsSupported ? UpdateState.NotChecked : UpdateState.NotSupported;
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

    /// <summary>通讯日志是否附带值十六进制（注入 Modbus 客户端工厂，重启后生效）</summary>
    [ObservableProperty]
    public partial bool HexValuesEnabled { get; set; }

    partial void OnHexValuesEnabledChanged(bool value)
        => HexValuesEnabledChanged?.Invoke(this, EventArgs.Empty);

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

    /// <summary>简洁版本号（抽屉底部与配置页共用）；读取入口程序集，保证本地发布与 CI 发布显示一致</summary>
    public static string AppVersion
        => "v" + ((Assembly.GetEntryAssembly() ?? typeof(ConfigViewModel).Assembly).GetName().Version?.ToString(3) ?? "-");

    /// <summary>语言热切换后刷新版本说明与导入导出状态文案</summary>
    protected override void OnCultureChangedCore()
    {
        OnPropertyChanged(nameof(ProjectTransferStatus));
        OnPropertyChanged(nameof(VersionUpdateText));
        OnPropertyChanged(nameof(VersionNotesText));
    }

    #endregion

    #region 日志目录

    /// <summary>当前平台是否支持打开日志目录（移动端与浏览器无文件管理器入口）</summary>
    public bool CanOpenLogDirectory => !FormFactor.IsMobileOS && !OperatingSystem.IsBrowser();

    /// <summary>打开日志目录；目录不存在先创建，失败只记日志不弹窗</summary>
    [RelayCommand]
    private void OpenLogDirectory()
    {
        if (!CanOpenLogDirectory)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(AppPaths.LogsDirectory);
            if (OperatingSystem.IsWindows())
            {
                Process.Start(new ProcessStartInfo(AppPaths.LogsDirectory) { UseShellExecute = true });
            }
            else if (OperatingSystem.IsMacOS())
            {
                Process.Start(new ProcessStartInfo("open", AppPaths.LogsDirectory));
            }
            else if (OperatingSystem.IsLinux())
            {
                Process.Start(new ProcessStartInfo("xdg-open", AppPaths.LogsDirectory));
            }
        }
        catch (Exception ex)
        {
            Serilog.Log.ForContext<ConfigViewModel>().Warning(ex, "打开日志目录失败");
        }
    }

    #endregion

    #region 工程导入导出

    // 记录资源键与参数，语言切换时重新格式化
    private (string Key, object[] Args)? _transferStatus;

    /// <summary>取当前内存中的完整工程（由外壳注入）</summary>
    public Func<PollerProject>? CaptureProject { get; set; }

    /// <summary>用导入的工程覆盖存储并停止本次运行的自动保存（由外壳注入）</summary>
    public Action<PollerProject>? ApplyImportedProject { get; set; }

    /// <summary>退出应用；为 null 表示当前平台只能由用户手动关闭</summary>
    public Func<Task>? ExitApplication { get; set; }

    /// <summary>导入前的备份目录</summary>
    public string BackupDirectory { get; set; } = AppPaths.BackupsDirectory;

    /// <summary>浏览器端没有可用的本地文件读写</summary>
    public bool CanTransferProject => !OperatingSystem.IsBrowser();

    public string ProjectTransferStatus
        => _transferStatus is { } status ? LangStrings.Format(status.Key, status.Args) : string.Empty;

    // 导入后内存里仍是旧工程，再导出或导入都会出错，须重启
    private bool _isImportPending;

    private bool CanRunTransfer() => !_isImportPending;

    [RelayCommand(CanExecute = nameof(CanRunTransfer))]
    private async Task ExportProjectAsync()
    {
        if (_dialogService is null || CaptureProject is null
            || !await _dialogService.ShowConfirmAsync(LangStrings.Get("Config_ExportProject"), LangStrings.Get("Config_ExportConfirm")))
        {
            return;
        }

        try
        {
            await using var stream = await _dialogService.OpenSaveFileAsync(
                $"DevicePoller-{DateTime.Now:yyyyMMdd}.json", "json", LangStrings.Get("Config_ProjectFileType"), ["*.json"]);
            if (stream is null)
            {
                return;
            }

            // 覆盖已有文件时部分系统的写入流不会自动截断
            if (stream.CanSeek)
            {
                stream.SetLength(0);
            }

            PollerProjectStore.Write(CaptureProject(), stream);
            SetTransferStatus("Config_Exported");
        }
        catch (Exception ex)
        {
            Serilog.Log.ForContext<ConfigViewModel>().Error(ex, "导出工程失败");
            SetTransferStatus("Config_ExportFailed", ex.Message);
        }
    }

    [RelayCommand(CanExecute = nameof(CanRunTransfer))]
    private async Task ImportProjectAsync()
    {
        if (_dialogService is null || CaptureProject is null || ApplyImportedProject is null)
        {
            return;
        }

        try
        {
            var file = await _dialogService.OpenReadFileAsync(LangStrings.Get("Config_ImportProject"), ["*.json"]);
            if (file is not { } selected)
            {
                return;
            }

            PollerProject? imported;
            string errorKey;
            await using (selected.Stream)
            {
                // 移动端的选择器流不保证支持同步读取，先异步拷入内存
                using var buffer = new MemoryStream();
                await selected.Stream.CopyToAsync(buffer);
                buffer.Position = 0;
                PollerProjectStore.TryRead(buffer, out imported, out errorKey);
            }

            if (imported is null)
            {
                SetTransferStatus(errorKey);
                return;
            }

            if (!await _dialogService.ShowConfirmAsync(
                    LangStrings.Get("Config_ImportProject"),
                    LangStrings.Format("Config_ImportConfirm", selected.Name, BackupDirectory)))
            {
                return;
            }

            var backup = PollerProjectStore.WriteBackup(CaptureProject(), BackupDirectory);
            ApplyImportedProject(imported);
            _isImportPending = true;
            ExportProjectCommand.NotifyCanExecuteChanged();
            ImportProjectCommand.NotifyCanExecuteChanged();
            SetTransferStatus("Config_Imported");
            Serilog.Log.ForContext<ConfigViewModel>().Information("已导入工程 文件={File} 备份={Backup}", selected.Name, backup);

            if (ExitApplication is not null
                && await _dialogService.ShowConfirmAsync(LangStrings.Get("Config_ImportProject"), LangStrings.Get("Config_ImportExit")))
            {
                await ExitApplication();
            }
        }
        catch (Exception ex)
        {
            Serilog.Log.ForContext<ConfigViewModel>().Error(ex, "导入工程失败");
            SetTransferStatus("Config_ImportFailed", ex.Message);
        }
    }

    private void SetTransferStatus(string key, params object[] args)
    {
        _transferStatus = (key, args);
        OnPropertyChanged(nameof(ProjectTransferStatus));
    }

    #endregion

    #region 版本更新

    /// <summary>重启应用以应用更新前的清理钩子，由外壳负责保存工程并关闭串口 / 落盘任务</summary>
    public Func<Task>? BeforeRestart { get; set; }

    /// <summary>启动时自动检查开关变化后触发，由外壳负责持久化工程</summary>
    public event EventHandler? AutoCheckChanged;

    [ObservableProperty]
    public partial bool IsAutoUpdateCheckEnabled { get; set; }

    partial void OnIsAutoUpdateCheckEnabledChanged(bool value)
    {
        RefreshUpdateText();
        AutoCheckChanged?.Invoke(this, EventArgs.Empty);
    }

    [ObservableProperty]
    public partial UpdateState UpdateStatus { get; set; }

    partial void OnUpdateStatusChanged(UpdateState value) => RefreshUpdateText();

    /// <summary>待更新版本号</summary>
    [ObservableProperty]
    public partial string? PendingUpdateVersion { get; set; }

    partial void OnPendingUpdateVersionChanged(string? value) => RefreshUpdateText();

    /// <summary>待更新版本的更新说明（Markdown 原文，按纯文本展示）</summary>
    [ObservableProperty]
    public partial string PendingUpdateNotes { get; set; } = string.Empty;

    partial void OnPendingUpdateNotesChanged(string value) => RefreshUpdateText();

    /// <summary>待下载包大小（字节）</summary>
    [ObservableProperty]
    public partial long PendingUpdateSizeBytes { get; set; }

    /// <summary>下载进度 0-100</summary>
    [ObservableProperty]
    public partial int DownloadProgress { get; set; }

    partial void OnDownloadProgressChanged(int value) => RefreshUpdateText();

    [ObservableProperty]
    public partial string? UpdateError { get; set; }

    partial void OnUpdateErrorChanged(string? value) => RefreshUpdateText();

    /// <summary>当前运行方式是否支持自动更新</summary>
    public bool IsUpdateSupported { get; }

    public bool IsUpdateBusy => UpdateStatus is UpdateState.Checking or UpdateState.Downloading;

    public bool IsDownloading => UpdateStatus == UpdateState.Downloading;

    public bool CanDownloadUpdate => UpdateStatus == UpdateState.UpdateAvailable;

    public bool CanRestartToUpdate => UpdateStatus == UpdateState.ReadyToRestart;

    /// <summary>版本更新卡片的状态文案</summary>
    public string VersionUpdateText
        => UpdateStatus switch
        {
            UpdateState.NotSupported => LangStrings.Get("Config_Update_NotSupported"),
            UpdateState.NotChecked => IsAutoUpdateCheckEnabled
                ? LangStrings.Get("Config_VersionUpdatePending")
                : LangStrings.Get("Config_Update_AutoCheckOff"),
            UpdateState.Checking => LangStrings.Get("Config_Update_Checking"),
            UpdateState.UpToDate => LangStrings.Get("Config_Update_UpToDate"),
            UpdateState.UpdateAvailable => LangStrings.Format("Config_Update_Available", PendingUpdateVersion ?? "-", PendingUpdateSizeText),
            UpdateState.Downloading => LangStrings.Format("Config_Update_Downloading", DownloadProgress),
            UpdateState.ReadyToRestart => LangStrings.Get("Config_Update_Ready"),
            UpdateState.Failed => LangStrings.Format("Config_Update_Failed", UpdateError ?? string.Empty),
            _ => string.Empty,
        };

    /// <summary>版本更新说明卡片文案：有待更新说明时显示说明，否则显示占位</summary>
    public string VersionNotesText
        => UpdateStatus is UpdateState.UpdateAvailable or UpdateState.ReadyToRestart && PendingUpdateNotes.Length > 0
            ? PendingUpdateNotes
            : LangStrings.Get("Config_VersionNotesEmpty");

    /// <summary>检查更新并刷新状态，返回本次结果（启动提示与设置页按钮共用）</summary>
    [RelayCommand]
    public async Task<UpdateCheckResult> CheckForUpdateAsync()
    {
        if (IsUpdateBusy)
        {
            return new UpdateCheckResult(UpdateStatus, PendingUpdateVersion, PendingUpdateNotes, PendingUpdateSizeBytes, UpdateError);
        }

        UpdateStatus = UpdateState.Checking;
        var result = await _updateService.CheckAsync();
        ApplyCheckResult(result);
        return result;
    }

    /// <summary>下载待更新版本到本地暂存，完成后等待用户重启</summary>
    [RelayCommand]
    public async Task DownloadUpdateAsync()
    {
        if (!CanDownloadUpdate)
        {
            return;
        }

        UpdateStatus = UpdateState.Downloading;
        DownloadProgress = 0;
        try
        {
            await _updateService.DownloadAsync(progress => DownloadProgress = progress);
            UpdateStatus = UpdateState.ReadyToRestart;
        }
        catch (Exception exception)
        {
            UpdateError = exception.Message;
            UpdateStatus = UpdateState.Failed;
        }
    }

    /// <summary>先执行退出清理，再应用更新并重启应用</summary>
    [RelayCommand]
    public async Task RestartToUpdateAsync()
    {
        if (!CanRestartToUpdate)
        {
            return;
        }

        if (BeforeRestart is { } beforeRestart)
        {
            await beforeRestart();
        }

        _updateService.ApplyAndRestart();
    }

    private void ApplyCheckResult(UpdateCheckResult result)
    {
        PendingUpdateVersion = result.Version;
        PendingUpdateNotes = result.NotesMarkdown;
        PendingUpdateSizeBytes = result.SizeBytes;
        UpdateError = result.Error;
        UpdateStatus = result.State;
    }

    /// <summary>待下载包大小的展示文本（如 24.4 MB）</summary>
    private string PendingUpdateSizeText
        => PendingUpdateSizeBytes <= 0 ? "-" : $"{PendingUpdateSizeBytes / 1048576.0:F1} MB";

    private void RefreshUpdateText()
    {
        OnPropertyChanged(nameof(VersionUpdateText));
        OnPropertyChanged(nameof(VersionNotesText));
        OnPropertyChanged(nameof(IsUpdateBusy));
        OnPropertyChanged(nameof(IsDownloading));
        OnPropertyChanged(nameof(CanDownloadUpdate));
        OnPropertyChanged(nameof(CanRestartToUpdate));
    }

    #endregion
}