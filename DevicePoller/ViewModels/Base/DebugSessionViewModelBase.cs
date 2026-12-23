using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Messaging;
using DevicePoller.Localization;
using DevicePoller.Services;
using DevicePoller.ViewModels.Serial;
using DevicePoller.ViewModels.Socket;

namespace DevicePoller.ViewModels.Base;

/// <summary>
/// 通讯调试会话（Socket / 串口）共享基类：会话标识与基础服务、工程变更通知、随工程保存的发送选项、输入与搜索、脚本与快捷指令管理、实时落盘
/// 两边行为不同的部分（定时脚本启停、日志过滤、删除 / 保存 / 落盘后的派生清理）经抽象或虚钩子交给派生类
/// </summary>
public abstract partial class DebugSessionViewModelBase : LocalizationAwareViewModelBase
{
    protected DebugSessionViewModelBase(string name, string group, IToastService? toastService, Action<Action>? dispatchToUi)
    {
        Name = name;
        Group = group;
        _toastService = toastService ?? NullToastService.Instance;
        _dispatchToUi = dispatchToUi ?? DefaultDispatchToUi;
        ScriptForm.SaveRequested += OnScriptFormSave;
        ScriptForm.CancelRequested += OnScriptFormCancel;
    }

    #region 会话标识与基础服务

    /// <summary>会话显示名</summary>
    public string Name { get; }

    /// <summary>所属分组名</summary>
    public string Group { get; }

    protected readonly IToastService _toastService;

    protected readonly Action<Action> _dispatchToUi;

    /// <summary>默认 UI 调度：已在 UI 线程则直接执行，否则投递到 UI 线程</summary>
    private static void DefaultDispatchToUi(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            action();
        }
        else
        {
            Dispatcher.UIThread.Post(action);
        }
    }

    #endregion

    #region 工程变更通知

    /// <summary>配置发生需要持久化变更时触发（由外壳订阅并自动保存工程）</summary>
    public event EventHandler? ProjectChanged;

    protected void RaiseProjectChanged() => ProjectChanged?.Invoke(this, EventArgs.Empty);

    #endregion

    #region 发送选项

    /// <summary>文本编码选项（仅文本模式生效）</summary>
    public static IReadOnlyList<TextEncodingKind> TextEncodingOptions { get; } =
        [TextEncodingKind.Utf8, TextEncodingKind.Gbk, TextEncodingKind.Ascii];

    /// <summary>发送附加校验模式选项</summary>
    public static IReadOnlyList<SendChecksumMode> ChecksumOptions { get; } =
    [
        SendChecksumMode.None,
        SendChecksumMode.Crc16Modbus,
        SendChecksumMode.Crc16Ccitt,
        SendChecksumMode.Crc16X25,
        SendChecksumMode.Sum8,
        SendChecksumMode.XorBcc,
        SendChecksumMode.Lrc,
    ];

    /// <summary>发送附加结束符模式选项</summary>
    public static IReadOnlyList<SendTerminatorMode> TerminatorOptions { get; } =
    [
        SendTerminatorMode.None,
        SendTerminatorMode.Cr,
        SendTerminatorMode.Lf,
        SendTerminatorMode.Crlf,
    ];

    /// <summary>发送附加校验模式（随工程保存）</summary>
    [ObservableProperty]
    public partial SendChecksumMode ChecksumMode { get; set; }

    /// <summary>发送附加结束符模式（随工程保存）</summary>
    [ObservableProperty]
    public partial SendTerminatorMode TerminatorMode { get; set; }

    /// <summary>发送自定义尾串（按当前编码模式解析，随工程保存）</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCustomSuffix))]
    public partial string CustomSuffix { get; set; } = string.Empty;

    /// <summary>是否有自定义尾串（控制清除按钮显示）</summary>
    public bool HasCustomSuffix => !string.IsNullOrEmpty(CustomSuffix);

    /// <summary>文本收发字符编码（默认 UTF-8，切换后仅对后续收发生效，随工程保存）</summary>
    [ObservableProperty]
    public partial TextEncodingKind TextEncoding { get; set; } = TextEncodingKind.Utf8;

    partial void OnChecksumModeChanged(SendChecksumMode value)
    {
        RaiseProjectChanged();
        OnSendOptionsChanged();
    }

    partial void OnTerminatorModeChanged(SendTerminatorMode value)
    {
        RaiseProjectChanged();
        OnSendOptionsChanged();
    }

    partial void OnCustomSuffixChanged(string value)
    {
        RaiseProjectChanged();
        OnSendOptionsChanged();
    }

    partial void OnTextEncodingChanged(TextEncodingKind value) => RaiseProjectChanged();

    /// <summary>校验 / 结束符 / 自定义尾串变化后的派生扩展点（如刷新发送栏摘要）；默认无操作</summary>
    protected virtual void OnSendOptionsChanged()
    {
    }

    /// <summary>清空自定义尾串</summary>
    [RelayCommand]
    private void ClearCustomSuffix() => CustomSuffix = string.Empty;

    #endregion

    #region 输入与搜索

    /// <summary>发送区内容文本（输入框清空时绑定可能回写 null，统一归为空字符串）</summary>
    [ObservableProperty]
    public partial string InputText { get; set; } = string.Empty;

    partial void OnInputTextChanged(string value)
    {
        if (value is null)
        {
            InputText = string.Empty;
        }
    }

    /// <summary>是否暂停日志自动滚动（暂停期间后台照常接收不丢数据）</summary>
    [ObservableProperty]
    public partial bool PauseAutoScroll { get; set; }

    /// <summary>内容搜索关键字（空表示不过滤）</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSearchText))]
    public partial string SearchText { get; set; } = string.Empty;

    /// <summary>是否有搜索关键字</summary>
    public bool HasSearchText => !string.IsNullOrEmpty(SearchText);

    partial void OnSearchTextChanged(string value) => OnSearchFilterChanged();

    /// <summary>清空搜索关键字</summary>
    [RelayCommand]
    private void ClearSearch() => SearchText = string.Empty;

    /// <summary>搜索条件变化后刷新过滤后的日志视图</summary>
    protected abstract void OnSearchFilterChanged();

    #endregion

    #region 脚本与快捷指令

    /// <summary>自动化脚本列表（定时 / 自动应答）</summary>
    public ObservableCollection<SocketScriptItemViewModel> Scripts { get; } = [];

    /// <summary>快捷指令列表（手动脚本）</summary>
    public ObservableCollection<SocketScriptItemViewModel> QuickCommands { get; } = [];

    /// <summary>脚本抽屉表单（新建与编辑共用）</summary>
    public SocketScriptFormViewModel ScriptForm { get; } = new();

    /// <summary>正在编辑的脚本；null 表示新建</summary>
    public SocketScriptItemViewModel? EditingScript { get; set; }

    /// <summary>快捷指令页内联草稿</summary>
    public QuickCommandDraftViewModel QuickDraft { get; } = new();

    /// <summary>脚本抽屉当前页签</summary>
    [ObservableProperty]
    public partial SocketScriptDrawerTab ActiveDrawerTab { get; set; } = SocketScriptDrawerTab.Quick;

    /// <summary>打开侧栏表单新建脚本</summary>
    [RelayCommand]
    private void OpenAddScriptForm()
    {
        EditingScript = null;
        ScriptForm.ResetToNew();
        ActiveDrawerTab = SocketScriptDrawerTab.Manage;
    }

    /// <summary>打开侧栏表单编辑脚本</summary>
    [RelayCommand]
    private void OpenEditScriptForm(SocketScriptItemViewModel? script)
    {
        if (script is null)
        {
            return;
        }

        EditingScript = script;
        ScriptForm.LoadFrom(script);
        ActiveDrawerTab = SocketScriptDrawerTab.Manage;
    }

    /// <summary>切换抽屉页签（页签按钮命令，参数为页签名）</summary>
    [RelayCommand]
    private void SetDrawerTab(string? tabName)
    {
        if (Enum.TryParse<SocketScriptDrawerTab>(tabName, ignoreCase: true, out var tab))
        {
            ActiveDrawerTab = tab;
        }
    }

    /// <summary>从快捷指令页添加手动脚本（校验通过后落库并清空草稿）</summary>
    [RelayCommand]
    private void AddQuickCommand()
    {
        var errorKey = QuickDraft.Validate();
        if (errorKey is not null)
        {
            QuickDraft.ErrorMessage = LangStrings.Get(errorKey);
            return;
        }

        var script = new SocketScriptItemViewModel
        {
            Name = QuickDraft.Name.Trim(),
            Content = QuickDraft.Content,
            UseHex = QuickDraft.UseHex,
            TextEncoding = QuickDraft.TextEncoding,
            ScriptType = DebugScriptType.Manual,
            Enabled = true,
            ChecksumMode = QuickDraft.ChecksumMode,
            TerminatorMode = QuickDraft.TerminatorMode,
        };
        AddScriptItem(script);
        RaiseProjectChanged();
        QuickDraft.Reset();
    }

    /// <summary>把条目加入对应列表并挂接启用开关：手动条目进快捷指令列表，其余进脚本列表</summary>
    protected void AddScriptItem(SocketScriptItemViewModel script)
    {
        script.EnabledChanged += OnScriptEnabledChanged;
        (script.IsAutomated ? Scripts : QuickCommands).Add(script);
    }

    /// <summary>从所在列表移除并停用其自动化；派生类在 OnScriptRemoved 中清理各自的选中 / 编辑状态</summary>
    protected void RemoveScriptItem(SocketScriptItemViewModel script)
    {
        StopTimedScript(script);
        script.EnabledChanged -= OnScriptEnabledChanged;
        (script.IsAutomated ? Scripts : QuickCommands).Remove(script);
        OnScriptRemoved(script);
    }

    /// <summary>表单取消请求：丢弃编辑内容并回到新建状态</summary>
    private void OnScriptFormCancel(object? sender, EventArgs e)
    {
        ScriptForm.ResetToNew();
        EditingScript = null;
    }

    /// <summary>表单保存请求：校验通过后新建或回写，定时发送的同步交给派生类</summary>
    private void OnScriptFormSave(object? sender, EventArgs e)
    {
        var errorKey = ScriptForm.Validate();
        if (errorKey is not null)
        {
            ScriptForm.ErrorMessage = LangStrings.Get(errorKey);
            return;
        }

        var created = EditingScript is null;
        var target = created ? new SocketScriptItemViewModel() : EditingScript!;
        ScriptForm.ApplyTo(target);
        if (created)
        {
            AddScriptItem(target);
        }

        OnScriptSaved(target, created);
        RaiseProjectChanged();
        ScriptForm.ResetToNew();
        EditingScript = null;
    }

    /// <summary>脚本启用开关变化时同步其定时发送并通知工程保存</summary>
    private void OnScriptEnabledChanged(object? sender, EventArgs e)
    {
        if (sender is not SocketScriptItemViewModel script)
        {
            return;
        }

        SyncTimedScript(script);
        RaiseProjectChanged();
    }

    /// <summary>按条目当前配置启动或停止其定时发送</summary>
    protected abstract void SyncTimedScript(SocketScriptItemViewModel script);

    /// <summary>停止条目的定时发送（未运行时无操作）</summary>
    protected abstract void StopTimedScript(SocketScriptItemViewModel script);

    /// <summary>条目被移除后的派生清理（如清掉选中项 / 编辑态）；默认无操作</summary>
    protected virtual void OnScriptRemoved(SocketScriptItemViewModel script)
    {
    }

    /// <summary>表单保存后的派生同步（如按新配置重启定时）；created 表示本次为新建</summary>
    protected virtual void OnScriptSaved(SocketScriptItemViewModel script, bool created)
    {
    }

    #endregion

    #region 实时落盘

    private SerialFileLogger? _fileLogger;

    /// <summary>是否开启实时日志落盘</summary>
    [ObservableProperty]
    public partial bool IsFileLogging { get; set; }

    /// <summary>实时日志落盘路径（流式启动时为界面展示名）</summary>
    [ObservableProperty]
    public partial string FileLogPath { get; set; } = string.Empty;

    /// <summary>当前落盘器（未开启时为 null）；派生类按各自日志条目格式追加文本行或 RX 原始字节</summary>
    protected SerialFileLogger? FileLogger => _fileLogger;

    /// <summary>按指定路径启动实时日志落盘（.bin 按原始 RX 流写入，其他后缀按格式化文本写入）</summary>
    public async Task StartFileLoggingAsync(string path)
        => await StartFileLoggingCoreAsync(
            () => new SerialFileLogger(path, path.EndsWith(".bin", StringComparison.OrdinalIgnoreCase), OnFileLoggerWriteError),
            path);

    /// <summary>按已打开的可写流启动实时日志落盘；displayName 为界面展示用（路径或选择器返回的文件名）</summary>
    public async Task StartFileLoggingAsync(Stream stream, string displayName)
        => await StartFileLoggingCoreAsync(
            () => new SerialFileLogger(stream, displayName.EndsWith(".bin", StringComparison.OrdinalIgnoreCase), OnFileLoggerWriteError),
            displayName);

    private async Task StartFileLoggingCoreAsync(Func<SerialFileLogger> create, string displayName)
    {
        await StopFileLoggingAsync();
        try
        {
            _fileLogger = create();
            FileLogPath = displayName;
            IsFileLogging = true;
            OnFileLoggingStarted(displayName);
        }
        catch (Exception ex)
        {
            Serilog.Log.ForContext(GetType()).Warning(ex, "实时落盘启动失败 会话={Session}", Name);
            FileLogPath = string.Empty;
            IsFileLogging = false;
            _toastService.ShowError(LangStrings.Format("Serial_ErrFileLoggingFailed", ex.Message));
        }
    }

    /// <summary>落盘启动成功后的派生扩展点（如在会话日志中记录）</summary>
    protected virtual void OnFileLoggingStarted(string displayName)
    {
    }

    /// <summary>停止实时日志落盘并刷盘关闭</summary>
    public async Task StopFileLoggingAsync()
    {
        var logger = _fileLogger;
        _fileLogger = null;
        IsFileLogging = false;
        FileLogPath = string.Empty;
        if (logger is not null)
        {
            await logger.DisposeAsync();
        }
    }

    /// <summary>落盘写入异常时自动安全关闭并提示（不影响正常收发）</summary>
    private void OnFileLoggerWriteError(string error)
    {
        Serilog.Log.ForContext(GetType()).Warning("实时落盘写入失败，已停止落盘 会话={Session} 原因={Error}", Name, error);
        _dispatchToUi(() =>
        {
            _ = StopFileLoggingAsync();
            _toastService.ShowError(LangStrings.Format("Serial_ErrFileLoggingFailed", error));
            OnFileLoggingStoppedByError(error);
        });
    }

    /// <summary>因写入异常被强制停止后的派生扩展点（如在会话日志中记录原因）</summary>
    protected virtual void OnFileLoggingStoppedByError(string error)
    {
    }

    #endregion
}
