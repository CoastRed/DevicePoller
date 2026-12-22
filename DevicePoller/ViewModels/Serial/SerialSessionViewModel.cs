using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Text;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Messaging;
using DevicePoller.Core.Serial;
using DevicePoller.Localization;
using DevicePoller.Services;
using DevicePoller.ViewModels.Base;
using DevicePoller.ViewModels.Dialogs;
using DevicePoller.ViewModels.Socket;

namespace DevicePoller.ViewModels.Serial;

/// <summary>串口会话生命周期状态</summary>
public enum SerialSessionState
{
    /// <summary>未打开</summary>
    Closed,

    /// <summary>正在打开</summary>
    Opening,

    /// <summary>已打开运行中</summary>
    Open,

    /// <summary>异常断开后自动重连中</summary>
    Reconnecting,

    /// <summary>打开失败或异常断开</summary>
    Faulted,
}

/// <summary>串口调试单会话工作区（连接参数锁定，运行期支持引脚、分帧、GBK、节流、重连、落盘与脚本）</summary>
public partial class SerialSessionViewModel : LocalizationAwareViewModelBase, IAsyncDisposable
{
    #region 字段与构造

    /// <summary>默认 UI 日志上限（FIFO 裁剪，独立于实时落盘）</summary>
    public const int DefaultMaxLogCount = 5000;

    /// <summary>默认 UI 批量节流合并周期（毫秒）</summary>
    public const int DefaultUiFlushIntervalMs = 40;

    /// <summary>发送历史最大条数</summary>
    public const int MaxSendHistoryCount = 20;

    /// <summary>定时脚本最小周期（毫秒）</summary>
    private const int MinScriptIntervalMs = 100;

    /// <summary>文件分块发送块大小（字节）</summary>
    private const int FileSendChunkSize = 1024;

    private readonly ISerialSessionFactory _factory;
    private readonly IToastService _toastService;
    private readonly IClipboardService _clipboardService;
    private readonly IDialogService _dialogService;
    private readonly Action<Action> _dispatchToUi;
    private readonly TimeProvider _timeProvider;
    private readonly int _maxLogCount;
    private readonly int _uiFlushIntervalMs;

    private readonly SerialFrameAggregator _frameAggregator;
    private readonly ConcurrentQueue<SerialLogEntry> _pendingLogs = new();
    private readonly Dictionary<SocketScriptItemViewModel, CancellationTokenSource> _timedScriptCts = [];

    private ISerialSession? _session;
    private SerialFileLogger? _fileLogger;
    private CancellationTokenSource? _reconnectCts;
    private CancellationTokenSource? _fileSendCts;
    private CancellationTokenSource? _replyCts;
    private int _flushScheduled;
    private bool _disposed;

    /// <summary>配置发生需要持久化变更时触发</summary>
    public event EventHandler? ProjectChanged;

    public SerialSessionViewModel(
        ISerialSessionFactory factory,
        SerialSessionConfig config,
        IToastService? toastService = null,
        IClipboardService? clipboardService = null,
        IDialogService? dialogService = null,
        Action<Action>? dispatchToUi = null,
        TimeProvider? timeProvider = null,
        int maxLogCount = DefaultMaxLogCount,
        int uiFlushIntervalMs = DefaultUiFlushIntervalMs)
    {
        _factory = factory;
        _toastService = toastService ?? NullToastService.Instance;
        _clipboardService = clipboardService ?? NullClipboardService.Instance;
        _dialogService = dialogService ?? NullSerialDialogService.Instance;
        _dispatchToUi = dispatchToUi ?? DefaultDispatchToUi;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _maxLogCount = Math.Max(10, maxLogCount);
        _uiFlushIntervalMs = Math.Max(0, uiFlushIntervalMs);

        Name = config.Name;
        Group = config.Group;
        LockedSettings = config.Settings;

        // 先创建分帧聚合器再赋值可观察属性，避免属性变更回调访问未初始化的聚合器
        var initialFrameMode = config.Settings.FrameMode;
        var initialTimeout = Math.Clamp(config.Settings.FrameTimeoutMilliseconds, 0, SerialSessionSettings.MaxFrameTimeoutMilliseconds);
        _frameAggregator = new SerialFrameAggregator(
            OnAggregatedFrameReady,
            initialFrameMode,
            initialTimeout,
            SerialFrameAggregator.DefaultMaxFrameBytes,
            _timeProvider);

        DtrEnable = config.Settings.DtrEnable;
        RtsEnable = !config.Settings.IsRtsControlledByHardware && config.Settings.RtsEnable;
        UseHex = config.Settings.UseHex;
        TextEncoding = config.Settings.TextEncoding;
        FrameMode = initialFrameMode;
        FrameTimeoutMilliseconds = initialTimeout;
        AutoReconnect = config.Settings.AutoReconnect;
        ReconnectIntervalMilliseconds = Math.Max(SerialSessionSettings.MinReconnectIntervalMilliseconds, config.Settings.ReconnectIntervalMilliseconds);
        ChecksumMode = config.Settings.ChecksumMode;
        TerminatorMode = config.Settings.TerminatorMode;
        CustomSuffix = config.Settings.CustomSuffix;
        InputText = string.Empty;
        StatusText = string.Empty;

        ScriptForm.SaveRequested += OnScriptFormSave;
        ScriptForm.CancelRequested += OnScriptFormCancel;
        foreach (var preset in config.PresetMessages)
        {
            AddScriptItem(SocketScriptItemViewModel.FromConfig(preset));
        }

        RefreshStatusText();
    }

    #endregion

    #region 锁定连接参数（创建后只读）

    /// <summary>会话显示名</summary>
    public string Name { get; }

    /// <summary>所属分组名</summary>
    public string Group { get; }

    /// <summary>创建时锁定的串口核心连接参数</summary>
    public SerialSessionSettings LockedSettings { get; }

    /// <summary>锁定端口名</summary>
    public string PortName => LockedSettings.PortName;

    /// <summary>锁定波特率</summary>
    public int BaudRate => LockedSettings.BaudRate;

    /// <summary>锁定数据位/校验/停止位简写（如 8N1）</summary>
    public string FrameSpec => LockedSettings.FormatFrameSpec();

    /// <summary>锁定流控方式</summary>
    public SerialHandshake Handshake => LockedSettings.Handshake;

    /// <summary>当前流控下是否允许手动切换 RTS</summary>
    public bool IsRtsEditable => !LockedSettings.IsRtsControlledByHardware;

    /// <summary>列表和顶部栏展示的参数摘要</summary>
    public string ParamsSummary => $"{PortName} · {BaudRate} · {FrameSpec}";

    /// <summary>不含端口名的波特率与帧格式摘要（配合端口徽章展示）</summary>
    public string BaudSpecDisplay => $"{BaudRate} · {FrameSpec}";

    #endregion

    #region 静态选项与计算属性

    /// <summary>文本编码选项</summary>
    public static IReadOnlyList<TextEncodingKind> TextEncodingOptions { get; } =
        [TextEncodingKind.Utf8, TextEncodingKind.Gbk, TextEncodingKind.Ascii];

    /// <summary>分帧模式选项</summary>
    public static IReadOnlyList<SerialFrameMode> FrameModeOptions { get; } =
        [SerialFrameMode.Timeout, SerialFrameMode.LineBreak, SerialFrameMode.Raw];

    /// <summary>方向过滤选项</summary>
    public static IReadOnlyList<SerialLogDirectionFilter> DirectionFilterOptions { get; } =
        [SerialLogDirectionFilter.All, SerialLogDirectionFilter.RxOnly, SerialLogDirectionFilter.TxOnly];

    /// <summary>发送校验选项</summary>
    public static IReadOnlyList<SendChecksumMode> ChecksumOptions => SocketSessionViewModel.ChecksumOptions;

    /// <summary>发送结束符选项</summary>
    public static IReadOnlyList<SendTerminatorMode> TerminatorOptions => SocketSessionViewModel.TerminatorOptions;

    /// <summary>是否已打开</summary>
    public bool IsOpen => State == SerialSessionState.Open;

    /// <summary>是否正在自动重连</summary>
    public bool IsReconnecting => State == SerialSessionState.Reconnecting;

    /// <summary>是否处于活动态（已打开、打开中或重连中，期间禁止删除会话）</summary>
    public bool IsActive => State is SerialSessionState.Opening or SerialSessionState.Open or SerialSessionState.Reconnecting;

    /// <summary>是否显示帧超时数值输入（仅超时分帧模式有效）</summary>
    public bool IsTimeoutFrameMode => FrameMode == SerialFrameMode.Timeout;

    /// <summary>是否有自定义尾串</summary>
    public bool HasCustomSuffix => !string.IsNullOrEmpty(CustomSuffix);

    /// <summary>是否有搜索关键字</summary>
    public bool HasSearchText => !string.IsNullOrEmpty(SearchText);

    /// <summary>是否存在硬件引脚支持</summary>
    public bool HasPinState => PinState.IsSupported && IsOpen;

    /// <summary>CTS 电平状态</summary>
    public bool CtsHolding => PinState.CtsHolding;

    /// <summary>DSR 电平状态</summary>
    public bool DsrHolding => PinState.DsrHolding;

    /// <summary>CD 电平状态</summary>
    public bool CdHolding => PinState.CdHolding;

    /// <summary>连接状态圆点颜色</summary>
    public IBrush StatusBrush => State switch
    {
        SerialSessionState.Open => Brushes.MediumSeaGreen,
        SerialSessionState.Opening or SerialSessionState.Reconnecting => Brushes.DarkOrange,
        SerialSessionState.Faulted => Brushes.IndianRed,
        _ => Brushes.Gray,
    };

    /// <summary>主开关按钮文本</summary>
    public string ToggleButtonText => LangStrings.Get(IsActive ? "Serial_Close" : "Serial_Open");

    /// <summary>统计汇总文本</summary>
    public string CounterSummary => $"TX: {TxBytes} B ({TxFrames})  ·  RX: {RxBytes} B ({RxFrames})";

    #endregion

    #region 可观察属性

    /// <summary>会话状态</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOpen))]
    [NotifyPropertyChangedFor(nameof(IsReconnecting))]
    [NotifyPropertyChangedFor(nameof(IsActive))]
    [NotifyPropertyChangedFor(nameof(HasPinState))]
    [NotifyPropertyChangedFor(nameof(StatusBrush))]
    [NotifyPropertyChangedFor(nameof(ToggleButtonText))]
    public partial SerialSessionState State { get; set; } = SerialSessionState.Closed;

    /// <summary>状态栏状态文案</summary>
    [ObservableProperty]
    public partial string StatusText { get; set; }

    /// <summary>硬件引脚状态快照</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPinState))]
    [NotifyPropertyChangedFor(nameof(CtsHolding))]
    [NotifyPropertyChangedFor(nameof(DsrHolding))]
    [NotifyPropertyChangedFor(nameof(CdHolding))]
    public partial SerialPinState PinState { get; set; } = SerialPinState.Unsupported;

    /// <summary>实时 DTR 电平开关</summary>
    [ObservableProperty]
    public partial bool DtrEnable { get; set; }

    /// <summary>实时 RTS 电平开关</summary>
    [ObservableProperty]
    public partial bool RtsEnable { get; set; }

    /// <summary>收发内容按十六进制解析与显示</summary>
    [ObservableProperty]
    public partial bool UseHex { get; set; }

    /// <summary>文本收发字符集（UTF-8 / GBK / ASCII）</summary>
    [ObservableProperty]
    public partial TextEncodingKind TextEncoding { get; set; }

    /// <summary>接收分帧模式</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTimeoutFrameMode))]
    public partial SerialFrameMode FrameMode { get; set; }

    /// <summary>超时分帧毫秒阈值（0~5000）</summary>
    [ObservableProperty]
    public partial int FrameTimeoutMilliseconds { get; set; }

    /// <summary>是否暂停日志自动滚动</summary>
    [ObservableProperty]
    public partial bool PauseAutoScroll { get; set; }

    /// <summary>方向过滤条件</summary>
    [ObservableProperty]
    public partial SerialLogDirectionFilter DirectionFilter { get; set; } = SerialLogDirectionFilter.All;

    /// <summary>关键字搜索过滤</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSearchText))]
    public partial string SearchText { get; set; } = string.Empty;

    /// <summary>是否开启断线自动重连</summary>
    [ObservableProperty]
    public partial bool AutoReconnect { get; set; }

    /// <summary>断线自动重连间隔（毫秒）</summary>
    [ObservableProperty]
    public partial int ReconnectIntervalMilliseconds { get; set; }

    /// <summary>发送后清空输入框</summary>
    [ObservableProperty]
    public partial bool ClearInputAfterSend { get; set; }

    /// <summary>发送附加校验模式</summary>
    [ObservableProperty]
    public partial SendChecksumMode ChecksumMode { get; set; }

    /// <summary>发送附加结束符模式</summary>
    [ObservableProperty]
    public partial SendTerminatorMode TerminatorMode { get; set; }

    /// <summary>发送自定义尾串</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCustomSuffix))]
    public partial string CustomSuffix { get; set; } = string.Empty;

    /// <summary>发送区输入文本（输入框清空时绑定可能回写 null，统一归为空字符串）</summary>
    [ObservableProperty]
    public partial string InputText { get; set; } = string.Empty;

    partial void OnInputTextChanged(string value)
    {
        if (value is null)
        {
            InputText = string.Empty;
        }
    }

    /// <summary>累计发送字节数</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CounterSummary))]
    public partial long TxBytes { get; set; }

    /// <summary>累计接收字节数</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CounterSummary))]
    public partial long RxBytes { get; set; }

    /// <summary>累计发送帧数</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CounterSummary))]
    public partial long TxFrames { get; set; }

    /// <summary>累计接收帧数</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CounterSummary))]
    public partial long RxFrames { get; set; }

    /// <summary>是否正在分块发送文件</summary>
    [ObservableProperty]
    public partial bool IsSendingFile { get; set; }

    /// <summary>文件发送进度（0~100）</summary>
    [ObservableProperty]
    public partial double FileSendProgress { get; set; }

    /// <summary>是否开启实时日志落盘</summary>
    [ObservableProperty]
    public partial bool IsFileLogging { get; set; }

    /// <summary>实时日志落盘路径</summary>
    [ObservableProperty]
    public partial string FileLogPath { get; set; } = string.Empty;

    /// <summary>右侧脚本抽屉是否展开</summary>
    [ObservableProperty]
    public partial bool IsScriptDrawerOpen { get; set; } = true;

    /// <summary>脚本抽屉当前页签</summary>
    [ObservableProperty]
    public partial SocketScriptDrawerTab ActiveDrawerTab { get; set; } = SocketScriptDrawerTab.Quick;

    /// <summary>全量内存日志条目（上限默认 5000 条）</summary>
    public ObservableCollection<SerialLogEntry> LogEntries { get; } = [];

    /// <summary>过滤后的展示日志条目</summary>
    public ObservableCollection<SerialLogEntry> FilteredLogEntries { get; } = [];

    /// <summary>发送历史列表（最近 20 条去重置顶）</summary>
    public ObservableCollection<string> SendHistory { get; } = [];

    /// <summary>预设脚本列表（定时 / 自动回复脚本，复用 Socket 脚本项 ViewModel；快捷指令另见 <see cref="QuickCommands"/>）</summary>
    public ObservableCollection<SocketScriptItemViewModel> Scripts { get; } = [];

    /// <summary>快捷指令列表（手动发送的 <see cref="DebugScriptType.Manual"/> 条目，与脚本分开展示）</summary>
    public ObservableCollection<SocketScriptItemViewModel> QuickCommands { get; } = [];

    /// <summary>脚本新建/编辑表单（与网络调试共用）</summary>
    public SocketScriptFormViewModel ScriptForm { get; } = new();

    /// <summary>当前编辑中的脚本（null 表示新建）</summary>
    public SocketScriptItemViewModel? EditingScript { get; set; }

    /// <summary>快捷指令内联新增草稿</summary>
    public QuickCommandDraftViewModel QuickDraft { get; } = new();

    #endregion

    #region 属性变更联动

    partial void OnDtrEnableChanged(bool value)
    {
        if (IsOpen && _session is not null)
        {
            try
            {
                _session.SetDtr(value);
            }
            catch (Exception ex)
            {
                Serilog.Log.ForContext<SerialSessionViewModel>().Warning(ex, "设置 DTR 失败 端口={PortName}", PortName);
                _toastService.ShowError(ex.Message);
            }
        }

        RaiseProjectChanged();
    }

    partial void OnRtsEnableChanged(bool value)
    {
        if (!IsRtsEditable)
        {
            return;
        }

        if (IsOpen && _session is not null)
        {
            try
            {
                _session.SetRts(value);
            }
            catch (Exception ex)
            {
                Serilog.Log.ForContext<SerialSessionViewModel>().Warning(ex, "设置 RTS 失败 端口={PortName}", PortName);
                _toastService.ShowError(ex.Message);
            }
        }

        RaiseProjectChanged();
    }

    partial void OnUseHexChanged(bool value)
    {
        // 切换十六进制/文本模式仅作用于后续新收发数据，历史记录保留当初模式不变
        RaiseProjectChanged();
    }

    partial void OnTextEncodingChanged(TextEncodingKind value)
    {
        // 切换文本编码仅作用于后续新收发数据，历史记录保留当初编码不变
        RaiseProjectChanged();
    }

    partial void OnFrameModeChanged(SerialFrameMode value)
    {
        _frameAggregator.Configure(value, FrameTimeoutMilliseconds);
        RaiseProjectChanged();
    }

    partial void OnFrameTimeoutMillisecondsChanged(int value)
    {
        var clamped = Math.Clamp(value, 0, SerialSessionSettings.MaxFrameTimeoutMilliseconds);
        if (clamped != value)
        {
            FrameTimeoutMilliseconds = clamped;
            return;
        }

        _frameAggregator.Configure(FrameMode, clamped);
        RaiseProjectChanged();
    }

    partial void OnAutoReconnectChanged(bool value)
    {
        if (!value && IsReconnecting)
        {
            CancelReconnect();
            State = SerialSessionState.Faulted;
            RefreshStatusText();
        }

        RaiseProjectChanged();
    }

    partial void OnChecksumModeChanged(SendChecksumMode value) => RaiseProjectChanged();

    partial void OnTerminatorModeChanged(SendTerminatorMode value) => RaiseProjectChanged();

    partial void OnCustomSuffixChanged(string value) => RaiseProjectChanged();

    partial void OnDirectionFilterChanged(SerialLogDirectionFilter value) => RebuildFilteredLogs();

    partial void OnSearchTextChanged(string value) => RebuildFilteredLogs();

    #endregion

    #region 命令：连接与硬件控制

    /// <summary>打开或关闭串口（重连中点击则取消重连并关闭）</summary>
    [RelayCommand]
    private async Task ToggleOpenAsync()
    {
        if (IsActive)
        {
            await CloseSessionAsync();
        }
        else
        {
            await OpenSessionAsync();
        }
    }

    /// <summary>打开串口会话</summary>
    [RelayCommand]
    public async Task OpenSessionAsync()
    {
        if (IsOpen || State == SerialSessionState.Opening)
        {
            return;
        }

        CancelReconnect();
        State = SerialSessionState.Opening;
        RefreshStatusText();

        var runtimeSettings = BuildCurrentSettings();
        var session = _factory.Create(runtimeSettings);
        session.DataReceived += OnSessionDataReceived;
        session.StateChanged += OnSessionStateChanged;
        session.PinChanged += OnSessionPinChanged;

        try
        {
            await session.OpenAsync();
            _session = session;
            PinState = session.PinState;
            State = SerialSessionState.Open;
            RefreshStatusText();
            _replyCts?.Dispose();
            _replyCts = new CancellationTokenSource();
            EnqueueSystemLog(LangStrings.Format("Serial_LogOpened", PortName, BaudRate, FrameSpec));
            StartEnabledTimedScripts();
        }
        catch (Exception ex)
        {
            DetachSessionEvents(session);
            await session.DisposeAsync();
            State = SerialSessionState.Faulted;
            RefreshStatusText();
            Serilog.Log.ForContext<SerialSessionViewModel>().Error(ex, "串口打开失败 端口={PortName} 波特率={BaudRate}", PortName, BaudRate);
            var friendly = FormatOpenError(ex);
            EnqueueSystemLog(friendly);
            _toastService.ShowError(friendly);
        }
    }

    /// <summary>关闭串口并停止所有定时任务、自动重连与文件发送</summary>
    [RelayCommand]
    public async Task CloseSessionAsync()
    {
        CancelReconnect();
        CancelFileSend();
        StopAllTimedScripts();
        CancelPendingReplies();
        _frameAggregator.Flush();

        var session = _session;
        _session = null;
        if (session is not null)
        {
            DetachSessionEvents(session);
            try
            {
                await session.CloseAsync();
            }
            catch
            {
                // 关闭过程忽略底层残余异常
            }
            finally
            {
                await session.DisposeAsync();
            }

            EnqueueSystemLog(LangStrings.Format("Serial_LogClosed", PortName));
        }

        PinState = SerialPinState.Unsupported;
        State = SerialSessionState.Closed;
        RefreshStatusText();
    }

    /// <summary>发送 100ms Break 信号</summary>
    [RelayCommand]
    private async Task SendBreakAsync()
    {
        if (!IsOpen || _session is null)
        {
            return;
        }

        try
        {
            await _session.SendBreakAsync(100);
            EnqueueSystemLog(LangStrings.Get("Serial_LogBreakSent"));
        }
        catch (Exception ex)
        {
            _toastService.ShowError(ex.Message);
        }
    }

    #endregion

    #region 命令：收发与文件传输

    /// <summary>发送输入框中的内容（自动应用 HEX/编码与校验/结束符/自定义尾串）</summary>
    [RelayCommand]
    private async Task SendAsync()
    {
        if (!IsOpen || _session is null)
        {
            _toastService.ShowError(LangStrings.Get("Serial_ErrNotOpen"));
            return;
        }

        if (string.IsNullOrEmpty(InputText))
        {
            return;
        }

        if (!MessageDataEncoder.TryParse(InputText, UseHex, TextEncoding, out var rawData))
        {
            _toastService.ShowError(LangStrings.Get("Socket_LogHexInvalid"));
            return;
        }

        if (!SendSuffixBuilder.TryBuild(rawData, ChecksumMode, TerminatorMode, CustomSuffix, UseHex, TextEncoding, out var payload, out var errorKey))
        {
            _toastService.ShowError(LangStrings.Get(errorKey));
            return;
        }

        try
        {
            await _session.SendAsync(payload);
            RecordSendHistory(InputText);
            RecordTxStats(payload.Length);
            EnqueueDataLog(SerialLogDirection.Tx, payload);
            if (ClearInputAfterSend)
            {
                InputText = string.Empty;
            }
        }
        catch (Exception ex)
        {
            EnqueueSystemLog(LangStrings.Format("Serial_LogSendFailed", ex.Message));
            _toastService.ShowError(ex.Message);
        }
    }

    /// <summary>回填历史发送项</summary>
    [RelayCommand]
    private void SelectHistory(string? text)
    {
        if (!string.IsNullOrEmpty(text))
        {
            InputText = text;
        }
    }

    /// <summary>选择本地文件按原始字节流分块发送</summary>
    [RelayCommand]
    private async Task SendFileAsync()
    {
        if (!IsOpen || _session is null)
        {
            _toastService.ShowError(LangStrings.Get("Serial_ErrNotOpen"));
            return;
        }

        if (IsSendingFile)
        {
            return;
        }

        var path = await _dialogService.PickOpenFilePathAsync(LangStrings.Get("Serial_PickSendFile"));
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return;
        }

        await SendFileFromPathAsync(path);
    }

    /// <summary>按指定本地路径分块发送文件（便于单元测试直接调用）</summary>
    public async Task SendFileFromPathAsync(string path)
    {
        if (!IsOpen || _session is null || !File.Exists(path))
        {
            return;
        }

        CancelFileSend();
        var cts = new CancellationTokenSource();
        _fileSendCts = cts;
        IsSendingFile = true;
        FileSendProgress = 0;

        try
        {
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, FileSendChunkSize, useAsync: true);
            var totalBytes = stream.Length;
            long sentBytes = 0;
            var buffer = new byte[FileSendChunkSize];
            while (true)
            {
                var read = await stream.ReadAsync(buffer.AsMemory(), cts.Token);
                if (read <= 0)
                {
                    break;
                }

                var chunk = read == buffer.Length ? buffer.ToArray() : buffer[..read].ToArray();
                await _session.SendAsync(chunk, cts.Token);
                sentBytes += read;
                RecordTxStats(read);
                FileSendProgress = totalBytes > 0 ? Math.Min(100, sentBytes * 100.0 / totalBytes) : 100;
            }

            FileSendProgress = 100;
            EnqueueSystemLog(LangStrings.Format("Serial_LogFileSent", Path.GetFileName(path), sentBytes));
        }
        catch (OperationCanceledException)
        {
            EnqueueSystemLog(LangStrings.Get("Serial_LogFileSendCancelled"));
        }
        catch (Exception ex)
        {
            EnqueueSystemLog(LangStrings.Format("Serial_LogSendFailed", ex.Message));
            _toastService.ShowError(ex.Message);
        }
        finally
        {
            IsSendingFile = false;
            if (ReferenceEquals(_fileSendCts, cts))
            {
                _fileSendCts = null;
            }

            cts.Dispose();
        }
    }

    /// <summary>取消正在进行的文件发送</summary>
    [RelayCommand]
    private void CancelFileSend()
    {
        var cts = _fileSendCts;
        if (cts is not null)
        {
            try
            {
                cts.Cancel();
            }
            catch
            {
                // 忽略已释放取消源
            }
        }
    }

    #endregion

    #region 命令：日志导出、实时落盘与辅助

    /// <summary>清空日志显示区</summary>
    [RelayCommand]
    private void ClearLogs()
    {
        while (_pendingLogs.TryDequeue(out _))
        {
        }

        LogEntries.Clear();
        FilteredLogEntries.Clear();
    }

    /// <summary>清零收发统计计数器</summary>
    [RelayCommand]
    private void ResetCounters()
    {
        TxBytes = 0;
        RxBytes = 0;
        TxFrames = 0;
        RxFrames = 0;
    }

    /// <summary>清空搜索条件</summary>
    [RelayCommand]
    private void ClearSearch() => SearchText = string.Empty;

    /// <summary>清空自定义尾串</summary>
    [RelayCommand]
    private void ClearCustomSuffix() => CustomSuffix = string.Empty;

    /// <summary>复制单条报文内容</summary>
    [RelayCommand]
    private void CopyEntryContent(SerialLogEntry? entry)
    {
        if (entry is not null) { _clipboardService.SetText(entry.Content); }
    }

    /// <summary>复制整行带时间戳日志</summary>
    [RelayCommand]
    private void CopyEntryLine(SerialLogEntry? entry)
    {
        if (entry is not null) { _clipboardService.SetText(entry.FormatExportLine()); }
    }

    /// <summary>导出文本日志（.txt/.log）</summary>
    [RelayCommand]
    private async Task ExportTextLogAsync()
    {
        var suggested = $"{SanitizeFileName(Name)}_{DateTime.Now:yyyyMMdd_HHmmss}.log";
        var path = await _dialogService.PickSaveFilePathAsync(
            suggested,
            "log",
            LangStrings.Get("Serial_LogFileType"),
            ["*.log", "*.txt"]);
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            var lines = LogEntries.Select(static e => e.FormatExportLine());
            await File.WriteAllLinesAsync(path, lines, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            _toastService.ShowSuccess(LangStrings.Format("Serial_ToastExported", Path.GetFileName(path)));
        }
        catch (Exception ex)
        {
            _toastService.ShowError(ex.Message);
        }
    }

    /// <summary>导出原始接收二进制文件（.bin，仅含 RX 字节流）</summary>
    [RelayCommand]
    private async Task ExportBinaryLogAsync()
    {
        var suggested = $"{SanitizeFileName(Name)}_{DateTime.Now:yyyyMMdd_HHmmss}.bin";
        var path = await _dialogService.PickSaveFilePathAsync(
            suggested,
            "bin",
            LangStrings.Get("Serial_BinFileType"),
            ["*.bin"]);
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            await using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 8192, useAsync: true);
            foreach (var entry in LogEntries)
            {
                if (entry.IsIncoming && entry.RawBytes.Length > 0)
                {
                    await fs.WriteAsync(entry.RawBytes.AsMemory());
                }
            }

            _toastService.ShowSuccess(LangStrings.Format("Serial_ToastExported", Path.GetFileName(path)));
        }
        catch (Exception ex)
        {
            _toastService.ShowError(ex.Message);
        }
    }

    /// <summary>开关实时日志落盘（选择 .bin 按原始 RX 流写入，其他后缀按格式化文本写入）</summary>
    [RelayCommand]
    private async Task ToggleFileLoggingAsync()
    {
        if (IsFileLogging)
        {
            await StopFileLoggingAsync();
            return;
        }

        var suggested = $"{SanitizeFileName(Name)}_{DateTime.Now:yyyyMMdd_HHmmss}.log";
        var path = await _dialogService.PickSaveFilePathAsync(
            suggested,
            "log",
            LangStrings.Get("Serial_LogFileType"),
            ["*.log", "*.txt", "*.bin"]);
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        await StartFileLoggingAsync(path);
    }

    /// <summary>按指定路径启动实时日志落盘（便于单元测试直接调用）</summary>
    public async Task StartFileLoggingAsync(string path)
    {
        await StopFileLoggingAsync();
        var binaryMode = path.EndsWith(".bin", StringComparison.OrdinalIgnoreCase);
        try
        {
            _fileLogger = new SerialFileLogger(path, binaryMode, OnFileLoggerWriteError);
            FileLogPath = path;
            IsFileLogging = true;
            EnqueueSystemLog(LangStrings.Format("Serial_LogFileLoggingStarted", path));
        }
        catch (Exception ex)
        {
            Serilog.Log.ForContext<SerialSessionViewModel>().Warning(ex, "实时落盘启动失败 端口={PortName}", PortName);
            FileLogPath = string.Empty;
            IsFileLogging = false;
            _toastService.ShowError(LangStrings.Format("Serial_ErrFileLoggingFailed", ex.Message));
        }
    }

    /// <summary>停止实时日志落盘并刷新文件流</summary>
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

    #endregion

    #region 命令：脚本抽屉与导入导出

    /// <summary>切换抽屉展开/收起</summary>
    [RelayCommand]
    private void ToggleScriptDrawer() => IsScriptDrawerOpen = !IsScriptDrawerOpen;

    /// <summary>按页签名切换脚本抽屉页签（对齐网络调试页交互）</summary>
    [RelayCommand]
    private void SetDrawerTab(string? tabName)
    {
        if (Enum.TryParse<SocketScriptDrawerTab>(tabName, ignoreCase: true, out var tab))
        {
            ActiveDrawerTab = tab;
        }
    }

    /// <summary>复制单条日志正文并弹出“已复制”轻提示（对齐网络调试复制按钮）</summary>
    [RelayCommand]
    private void CopyLogEntry(SerialLogEntry? entry)
    {
        if (entry is null)
        {
            return;
        }

        _clipboardService.SetText(entry.Content);
        _toastService.ShowSuccess(LangStrings.Get("Socket_Copied"));
    }

    /// <summary>发送脚本条目（对齐网络调试脚本抽屉命令名）</summary>
    [RelayCommand]
    private Task SendScriptAsync(SocketScriptItemViewModel? script) => ExecuteScriptAsync(script);

    /// <summary>快捷指令气泡确认删除（对齐网络调试脚本抽屉命令名）</summary>
    [RelayCommand]
    private void DeleteQuickCommand(SocketScriptItemViewModel? script) => RemoveScript(script);

    /// <summary>打开新增脚本表单（对齐网络调试脚本抽屉命令名）</summary>
    [RelayCommand]
    private void OpenAddScriptForm() => BeginAddScript();

    /// <summary>编辑脚本条目（对齐网络调试脚本抽屉命令名）</summary>
    [RelayCommand]
    private void OpenEditScriptForm(SocketScriptItemViewModel? script) => BeginEditScript(script);

    /// <summary>删除脚本条目（对齐网络调试脚本抽屉命令名）</summary>
    [RelayCommand]
    private void DeleteScript(SocketScriptItemViewModel? script) => RemoveScript(script);

    /// <summary>新增快捷指令（内联草稿）</summary>
    [RelayCommand]
    private void AddQuickCommand()
    {
        var errorKey = QuickDraft.Validate();
        if (errorKey is not null)
        {
            QuickDraft.ErrorMessage = LangStrings.Get(errorKey);
            return;
        }

        var item = new SocketScriptItemViewModel
        {
            Name = QuickDraft.Name.Trim(),
            Content = QuickDraft.Content,
            UseHex = QuickDraft.UseHex,
            TextEncoding = QuickDraft.TextEncoding,
            ScriptType = DebugScriptType.Manual,
            ChecksumMode = QuickDraft.ChecksumMode,
            TerminatorMode = QuickDraft.TerminatorMode,
        };
        AddScriptItem(item);
        QuickDraft.Reset();
        RaiseProjectChanged();
    }

    /// <summary>打开新建脚本表单</summary>
    [RelayCommand]
    private void BeginAddScript()
    {
        EditingScript = null;
        ScriptForm.ResetToNew();
        ActiveDrawerTab = SocketScriptDrawerTab.Manage;
    }

    /// <summary>打开编辑脚本表单</summary>
    [RelayCommand]
    private void BeginEditScript(SocketScriptItemViewModel? script)
    {
        if (script is null)
        {
            return;
        }

        EditingScript = script;
        ScriptForm.LoadFrom(script);
        ActiveDrawerTab = SocketScriptDrawerTab.Manage;
    }

    /// <summary>删除脚本条目</summary>
    [RelayCommand]
    private void RemoveScript(SocketScriptItemViewModel? script)
    {
        if (script is null)
        {
            return;
        }

        StopTimedScript(script);
        script.EnabledChanged -= OnScriptEnabledChanged;
        (script.IsAutomated ? Scripts : QuickCommands).Remove(script);
        if (ReferenceEquals(EditingScript, script))
        {
            EditingScript = null;
            ScriptForm.ResetToNew();
        }

        RaiseProjectChanged();
    }

    /// <summary>立即执行一条脚本发送</summary>
    [RelayCommand]
    public async Task ExecuteScriptAsync(SocketScriptItemViewModel? script)
    {
        if (script is null)
        {
            return;
        }

        if (!IsOpen || _session is null)
        {
            _toastService.ShowError(LangStrings.Get("Serial_ErrNotOpen"));
            return;
        }

        if (!MessageDataEncoder.TryParse(script.Content, script.UseHex, script.TextEncoding, out var raw))
        {
            _toastService.ShowError(LangStrings.Get("Socket_LogHexInvalid"));
            return;
        }

        await SendScriptPayloadAsync(script, raw, "TX");
    }

    /// <summary>导出当前会话脚本集为 JSON</summary>
    [RelayCommand]
    private async Task ExportScriptsAsync()
    {
        // 导出文件同时包含快捷指令与脚本，导入时按类型各归各列表
        var presets = QuickCommands.Concat(Scripts).Select(static s => s.ToConfig()).ToList();
        if (presets.Count == 0)
        {
            _toastService.ShowError(LangStrings.Get("Serial_ErrNoScriptsToExport"));
            return;
        }

        var suggested = $"{SanitizeFileName(Name)}_scripts.json";
        var path = await _dialogService.PickSaveFilePathAsync(
            suggested,
            "json",
            LangStrings.Get("Serial_JsonFileType"),
            ["*.json"]);
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            var json = DebugPresetMessageSerializer.Serialize(presets);
            await File.WriteAllTextAsync(path, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            _toastService.ShowSuccess(LangStrings.Format("Serial_ToastScriptsExported", presets.Count));
        }
        catch (Exception ex)
        {
            _toastService.ShowError(ex.Message);
        }
    }

    /// <summary>从 JSON 文件导入并追加脚本集</summary>
    [RelayCommand]
    private async Task ImportScriptsAsync()
    {
        var path = await _dialogService.PickOpenFilePathAsync(LangStrings.Get("Serial_PickImportScripts"), ["*.json"]);
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return;
        }

        await ImportScriptsFromPathAsync(path);
    }

    /// <summary>从指定路径导入脚本集（便于单元测试直接调用）</summary>
    public async Task<int> ImportScriptsFromPathAsync(string path)
    {
        if (!File.Exists(path))
        {
            return 0;
        }

        var json = await File.ReadAllTextAsync(path);
        if (!DebugPresetMessageSerializer.TryDeserialize(json, out var imported))
        {
            _toastService.ShowError(LangStrings.Get("Serial_ErrInvalidScriptFile"));
            return 0;
        }

        foreach (var preset in imported)
        {
            var item = SocketScriptItemViewModel.FromConfig(preset);
            AddScriptItem(item);
            if (IsOpen && item.Enabled && item.ScriptType == DebugScriptType.Timed)
            {
                StartTimedScript(item);
            }
        }

        if (imported.Count > 0)
        {
            RaiseProjectChanged();
            _toastService.ShowSuccess(LangStrings.Format("Serial_ToastScriptsImported", imported.Count));
        }

        return imported.Count;
    }

    #endregion

    #region 持久化导出与生命周期

    /// <summary>导出当前完整会话配置以写入工程文件</summary>
    public SerialSessionConfig ToConfig() => new()
    {
        Name = Name,
        Group = Group,
        Settings = BuildCurrentSettings(),
        PresetMessages = QuickCommands.Concat(Scripts).Select(static s => s.ToConfig()).ToList(),
    };

    /// <summary>刷新依赖当前语言的展示文案</summary>
    public void RefreshLocalization()
    {
        RefreshStatusText();
        OnPropertyChanged(nameof(ToggleButtonText));
    }

    /// <inheritdoc />
    protected override void OnCultureChangedCore() => RefreshLocalization();

    /// <inheritdoc />
    protected override void DisposeCore()
    {
        _ = DisposeAsync();
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await CloseSessionAsync();
        await StopFileLoggingAsync();
        _frameAggregator.Dispose();
    }

    #endregion

    #region 私有方法：接收聚合、节流与脚本自动化

    private SerialSessionSettings BuildCurrentSettings() => LockedSettings with
    {
        DtrEnable = DtrEnable,
        RtsEnable = IsRtsEditable && RtsEnable,
        UseHex = UseHex,
        TextEncoding = TextEncoding,
        FrameMode = FrameMode,
        FrameTimeoutMilliseconds = FrameTimeoutMilliseconds,
        AutoReconnect = AutoReconnect,
        ReconnectIntervalMilliseconds = ReconnectIntervalMilliseconds,
        ChecksumMode = ChecksumMode,
        TerminatorMode = TerminatorMode,
        CustomSuffix = CustomSuffix,
    };

    private void OnSessionDataReceived(object? sender, SerialDataReceivedEventArgs e)
    {
        _frameAggregator.Append(e.Data);
    }

    private void OnAggregatedFrameReady(byte[] frame)
    {
        _dispatchToUi(() =>
        {
            RxBytes += frame.Length;
            RxFrames++;
        });
        EnqueueDataLog(SerialLogDirection.Rx, frame);
        EvaluateAutoReplyScripts(frame);
    }

    private void OnSessionPinChanged(object? sender, SerialPinChangedEventArgs e)
    {
        _dispatchToUi(() => PinState = e.PinState);
    }

    private void OnSessionStateChanged(object? sender, SerialStateChangedEventArgs e)
    {
        if (!e.IsOpen && e.IsUnexpectedDisconnect)
        {
            _dispatchToUi(() => _ = HandleUnexpectedDisconnectAsync(e.Message));
        }
    }

    private async Task HandleUnexpectedDisconnectAsync(string reason)
    {
        StopAllTimedScripts();
        CancelFileSend();
        CancelPendingReplies();
        _frameAggregator.Flush();

        var oldSession = _session;
        _session = null;
        if (oldSession is not null)
        {
            DetachSessionEvents(oldSession);
            await oldSession.DisposeAsync();
        }

        PinState = SerialPinState.Unsupported;
        EnqueueSystemLog(LangStrings.Format("Serial_LogUnexpectedDisconnect", PortName, reason));

        if (AutoReconnect && !_disposed)
        {
            StartReconnectLoop();
        }
        else
        {
            State = SerialSessionState.Faulted;
            RefreshStatusText();
            _toastService.ShowError(LangStrings.Format("Serial_LogUnexpectedDisconnect", PortName, reason));
        }
    }

    private void StartReconnectLoop()
    {
        CancelReconnect();
        var cts = new CancellationTokenSource();
        _reconnectCts = cts;
        State = SerialSessionState.Reconnecting;
        RefreshStatusText();
        EnqueueSystemLog(LangStrings.Format("Serial_LogReconnecting", PortName));

        _ = Task.Run(() => RunReconnectLoopAsync(cts), CancellationToken.None);
    }

    private async Task RunReconnectLoopAsync(CancellationTokenSource cts)
    {
        var token = cts.Token;
        var interval = TimeSpan.FromMilliseconds(Math.Max(SerialSessionSettings.MinReconnectIntervalMilliseconds, ReconnectIntervalMilliseconds));
        while (!token.IsCancellationRequested && !_disposed)
        {
            try
            {
                await Task.Delay(interval, _timeProvider, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            if (token.IsCancellationRequested || _disposed)
            {
                return;
            }

            var candidate = _factory.Create(BuildCurrentSettings());
            candidate.DataReceived += OnSessionDataReceived;
            candidate.StateChanged += OnSessionStateChanged;
            candidate.PinChanged += OnSessionPinChanged;
            try
            {
                await candidate.OpenAsync(token).ConfigureAwait(false);
                _dispatchToUi(() =>
                {
                    if (token.IsCancellationRequested || _disposed)
                    {
                        _ = candidate.DisposeAsync();
                        return;
                    }

                    _session = candidate;
                    PinState = candidate.PinState;
                    State = SerialSessionState.Open;
                    RefreshStatusText();
                    _replyCts?.Dispose();
                    _replyCts = new CancellationTokenSource();
                    EnqueueSystemLog(LangStrings.Format("Serial_LogReconnected", PortName));
                    StartEnabledTimedScripts();
                });
                return;
            }
            catch
            {
                DetachSessionEvents(candidate);
                await candidate.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    private void CancelReconnect()
    {
        var cts = _reconnectCts;
        _reconnectCts = null;
        if (cts is not null)
        {
            try
            {
                cts.Cancel();
            }
            catch
            {
                // 忽略已释放
            }
            finally
            {
                cts.Dispose();
            }
        }
    }

    private void CancelPendingReplies()
    {
        var cts = _replyCts;
        _replyCts = null;
        if (cts is not null)
        {
            try
            {
                cts.Cancel();
            }
            catch
            {
                // 忽略已释放
            }
            finally
            {
                cts.Dispose();
            }
        }
    }

    private void EvaluateAutoReplyScripts(byte[] receivedFrame)
    {
        if (!IsOpen || _session is null)
        {
            return;
        }

        var snapshot = Scripts.ToArray();
        var replyToken = _replyCts?.Token ?? CancellationToken.None;
        foreach (var script in snapshot)
        {
            if (!script.Enabled || script.ScriptType != DebugScriptType.AutoReply)
            {
                continue;
            }

            if (!IsAutoReplyMatched(script, receivedFrame))
            {
                continue;
            }

            byte[] replyRaw;
            if (script.UseHex)
            {
                if (!MessageReplyTemplate.TryRender(script.Content, receivedFrame, out replyRaw))
                {
                    continue;
                }
            }
            else if (!MessageDataEncoder.TryParse(script.Content, false, script.TextEncoding, out replyRaw))
            {
                continue;
            }

            var delayMs = Math.Clamp(script.ReplyDelayMilliseconds, 0, DebugPresetMessageSerializer.MaxReplyDelayMilliseconds);
            _ = ExecuteAutoReplyAsync(script, replyRaw, delayMs, replyToken);
        }
    }

    private bool IsAutoReplyMatched(SocketScriptItemViewModel script, byte[] receivedFrame)
    {
        if (!string.IsNullOrEmpty(script.MatchPattern)
            && !MessageScriptMatcher.Matches(receivedFrame, script.UseHex, script.MatchType, script.MatchPattern, script.TextEncoding))
        {
            return false;
        }

        if (script.UseHex)
        {
            if (!string.IsNullOrWhiteSpace(script.GroupMatchRules)
                && (!MessageScriptMatcher.TryParseGroupRules(script.GroupMatchRules, out var rules)
                    || !MessageScriptMatcher.MatchesGroups(receivedFrame, rules)))
            {
                return false;
            }

            if (script.MatchLengthEnabled
                && !MessageScriptMatcher.MatchesLength(receivedFrame, script.MatchLengthValue))
            {
                return false;
            }

            return !string.IsNullOrEmpty(script.MatchPattern)
                   || !string.IsNullOrWhiteSpace(script.GroupMatchRules)
                   || script.MatchLengthEnabled;
        }

        return !string.IsNullOrEmpty(script.MatchPattern);
    }

    private async Task ExecuteAutoReplyAsync(
        SocketScriptItemViewModel script,
        byte[] replyRaw,
        int delayMs,
        CancellationToken cancellationToken)
    {
        try
        {
            if (delayMs > 0)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(delayMs), _timeProvider, cancellationToken).ConfigureAwait(false);
            }

            if (cancellationToken.IsCancellationRequested || !IsOpen)
            {
                return;
            }

            await SendScriptPayloadAsync(script, replyRaw, LangStrings.Get("Socket_DirAutoReply")).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // 会话关闭取消延迟应答
        }
    }

    private async Task SendScriptPayloadAsync(SocketScriptItemViewModel script, byte[] rawData, string directionLabel)
    {
        var session = _session;
        if (!IsOpen || session is null)
        {
            return;
        }

        if (!SendSuffixBuilder.TryBuild(
                rawData,
                script.ChecksumMode,
                script.TerminatorMode,
                script.CustomSuffix,
                script.UseHex,
                script.TextEncoding,
                out var payload,
                out var errorKey))
        {
            _dispatchToUi(() => _toastService.ShowError(LangStrings.Get(errorKey)));
            return;
        }

        try
        {
            await session.SendAsync(payload).ConfigureAwait(false);
            _dispatchToUi(() => RecordTxStats(payload.Length));
            EnqueueDataLog(SerialLogDirection.Tx, payload, isFromScript: true, directionOverride: directionLabel, useHexOverride: script.UseHex, textEncodingOverride: script.TextEncoding);
        }
        catch (Exception ex)
        {
            EnqueueSystemLog(LangStrings.Format("Serial_LogSendFailed", ex.Message));
        }
    }

    // 手动条目进快捷指令列表，其余进脚本列表
    private void AddScriptItem(SocketScriptItemViewModel item)
    {
        item.EnabledChanged += OnScriptEnabledChanged;
        (item.IsAutomated ? Scripts : QuickCommands).Add(item);
    }

    private void OnScriptEnabledChanged(object? sender, EventArgs e)
    {
        if (sender is not SocketScriptItemViewModel script)
        {
            return;
        }

        if (script.ScriptType == DebugScriptType.Timed)
        {
            if (script.Enabled && IsOpen)
            {
                StartTimedScript(script);
            }
            else
            {
                StopTimedScript(script);
            }
        }

        RaiseProjectChanged();
    }

    private void OnScriptFormSave(object? sender, EventArgs e)
    {
        if (EditingScript is null)
        {
            var created = new SocketScriptItemViewModel();
            ScriptForm.ApplyTo(created);
            AddScriptItem(created);
            if (created.Enabled && created.ScriptType == DebugScriptType.Timed && IsOpen)
            {
                StartTimedScript(created);
            }
        }
        else
        {
            StopTimedScript(EditingScript);
            ScriptForm.ApplyTo(EditingScript);
            if (EditingScript.Enabled && EditingScript.ScriptType == DebugScriptType.Timed && IsOpen)
            {
                StartTimedScript(EditingScript);
            }

            EditingScript = null;
        }

        ScriptForm.ResetToNew();
        RaiseProjectChanged();
    }

    private void OnScriptFormCancel(object? sender, EventArgs e)
    {
        EditingScript = null;
        ScriptForm.ResetToNew();
    }

    private void StartEnabledTimedScripts()
    {
        foreach (var script in Scripts)
        {
            if (script.Enabled && script.ScriptType == DebugScriptType.Timed)
            {
                StartTimedScript(script);
            }
        }
    }

    private void StartTimedScript(SocketScriptItemViewModel script)
    {
        StopTimedScript(script);
        var cts = new CancellationTokenSource();
        _timedScriptCts[script] = cts;
        var interval = TimeSpan.FromMilliseconds(Math.Max(MinScriptIntervalMs, script.IntervalMilliseconds));

        _ = Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(interval, _timeProvider);
            try
            {
                while (await timer.WaitForNextTickAsync(cts.Token).ConfigureAwait(false))
                {
                    if (!IsOpen || !script.Enabled)
                    {
                        break;
                    }

                    if (MessageDataEncoder.TryParse(script.Content, script.UseHex, script.TextEncoding, out var raw))
                    {
                        await SendScriptPayloadAsync(script, raw, LangStrings.Get("Socket_DirAutoSend")).ConfigureAwait(false);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // 正常停止
            }
        }, CancellationToken.None);
    }

    private void StopTimedScript(SocketScriptItemViewModel script)
    {
        if (_timedScriptCts.Remove(script, out var cts))
        {
            try
            {
                cts.Cancel();
            }
            catch
            {
                // 忽略已释放
            }
            finally
            {
                cts.Dispose();
            }
        }
    }

    private void StopAllTimedScripts()
    {
        foreach (var cts in _timedScriptCts.Values)
        {
            try
            {
                cts.Cancel();
            }
            catch
            {
                // 忽略已释放
            }
            finally
            {
                cts.Dispose();
            }
        }

        _timedScriptCts.Clear();
    }

    private void EnqueueDataLog(
        SerialLogDirection direction,
        byte[] data,
        bool isFromScript = false,
        string? directionOverride = null,
        bool? useHexOverride = null, TextEncodingKind? textEncodingOverride = null)
    {
        var entry = new SerialLogEntry(
            _timeProvider.GetUtcNow(),
            direction,
            data,
            useHexOverride ?? UseHex,
            textEncodingOverride ?? TextEncoding,
            isFromScript: isFromScript,
            directionOverride: directionOverride);
        EnqueueLogEntry(entry);
    }

    private void EnqueueSystemLog(string message)
    {
        var entry = new SerialLogEntry(
            _timeProvider.GetUtcNow(),
            SerialLogDirection.System,
            [],
            useHex: false,
            TextEncoding,
            systemMessage: message);
        EnqueueLogEntry(entry);
    }

    private void EnqueueLogEntry(SerialLogEntry entry)
    {
        // 实时落盘独立于 UI 5000 条裁剪上限，每帧直接入异步写盘通道
        _fileLogger?.Enqueue(entry);
        _pendingLogs.Enqueue(entry);

        if (_uiFlushIntervalMs <= 0)
        {
            _dispatchToUi(DrainPendingLogsOnUi);
            return;
        }

        if (Interlocked.CompareExchange(ref _flushScheduled, 1, 0) == 0)
        {
            _ = Task.Run(async () =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(_uiFlushIntervalMs), _timeProvider).ConfigureAwait(false);
                Interlocked.Exchange(ref _flushScheduled, 0);
                _dispatchToUi(DrainPendingLogsOnUi);
            });
        }
    }

    private void DrainPendingLogsOnUi()
    {
        var batch = new List<SerialLogEntry>();
        while (_pendingLogs.TryDequeue(out var entry))
        {
            batch.Add(entry);
        }

        if (batch.Count == 0)
        {
            return;
        }

        foreach (var entry in batch)
        {
            LogEntries.Add(entry);
            if (MatchesFilter(entry))
            {
                FilteredLogEntries.Add(entry);
            }
        }

        while (LogEntries.Count > _maxLogCount)
        {
            var removed = LogEntries[0];
            LogEntries.RemoveAt(0);
            if (FilteredLogEntries.Count > 0 && ReferenceEquals(FilteredLogEntries[0], removed))
            {
                FilteredLogEntries.RemoveAt(0);
            }
        }
    }

    private void RebuildFilteredLogs()
    {
        FilteredLogEntries.Clear();
        foreach (var entry in LogEntries)
        {
            if (MatchesFilter(entry))
            {
                FilteredLogEntries.Add(entry);
            }
        }
    }

    private bool MatchesFilter(SerialLogEntry entry)
    {
        var dirPass = DirectionFilter switch
        {
            SerialLogDirectionFilter.RxOnly => entry.IsIncoming,
            SerialLogDirectionFilter.TxOnly => entry.IsOutgoing,
            _ => true,
        };
        if (!dirPass)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(SearchText))
        {
            return true;
        }

        return entry.Content.Contains(SearchText, StringComparison.OrdinalIgnoreCase)
               || entry.DirectionLabel.Contains(SearchText, StringComparison.OrdinalIgnoreCase);
    }

    private void RecordSendHistory(string text)
    {
        for (var i = SendHistory.Count - 1; i >= 0; i--)
        {
            if (string.Equals(SendHistory[i], text, StringComparison.Ordinal))
            {
                SendHistory.RemoveAt(i);
            }
        }

        SendHistory.Insert(0, text);
        while (SendHistory.Count > MaxSendHistoryCount)
        {
            SendHistory.RemoveAt(SendHistory.Count - 1);
        }
    }

    private void RecordTxStats(int bytes)
    {
        TxBytes += bytes;
        TxFrames++;
    }

    private void OnFileLoggerWriteError(string error)
    {
        _dispatchToUi(() =>
        {
            IsFileLogging = false;
            FileLogPath = string.Empty;
            var logger = _fileLogger;
            _fileLogger = null;
            if (logger is not null)
            {
                _ = logger.DisposeAsync();
            }

            Serilog.Log.ForContext<SerialSessionViewModel>().Warning("实时落盘写入失败，已停止落盘 端口={PortName} 原因={Error}", PortName, error);
            var message = LangStrings.Format("Serial_ErrFileLoggingFailed", error);
            EnqueueSystemLog(message);
            _toastService.ShowError(message);
        });
    }

    private void RefreshStatusText()
    {
        StatusText = LangStrings.Get(State switch
        {
            SerialSessionState.Opening => "Serial_StatusOpening",
            SerialSessionState.Open => "Serial_StatusOpen",
            SerialSessionState.Reconnecting => "Serial_StatusReconnecting",
            SerialSessionState.Faulted => "Serial_StatusFaulted",
            _ => "Serial_StatusClosed",
        });
    }

    private string FormatOpenError(Exception ex)
    {
        if (ex is UnauthorizedAccessException)
        {
            return OperatingSystem.IsLinux()
                ? LangStrings.Format("Serial_ErrPortLinuxPermission", PortName)
                : LangStrings.Format("Serial_ErrPortAccessDenied", PortName);
        }

        return LangStrings.Format("Serial_ErrOpenFailed", PortName, ex.Message);
    }

    private void DetachSessionEvents(ISerialSession session)
    {
        session.DataReceived -= OnSessionDataReceived;
        session.StateChanged -= OnSessionStateChanged;
        session.PinChanged -= OnSessionPinChanged;
    }

    private void RaiseProjectChanged() => ProjectChanged?.Invoke(this, EventArgs.Empty);

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(name.Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray()).Trim();
        return string.IsNullOrEmpty(cleaned) ? "serial" : cleaned;
    }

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

    private sealed class NullSerialDialogService : IDialogService
    {
        public static readonly NullSerialDialogService Instance = new();

        public Task<ConnectionDialogResult?> ShowConnectionDialogAsync(ConnectionDialogViewModel viewModel)
            => Task.FromResult<ConnectionDialogResult?>(null);

        public Task<bool> ShowConfirmAsync(string title, string message) => Task.FromResult(false);

        public Task<SocketSessionDialogResult?> ShowSocketSessionDialogAsync(SocketSessionDialogViewModel viewModel)
            => Task.FromResult<SocketSessionDialogResult?>(null);

        public Task<SerialSessionDialogResult?> ShowSerialSessionDialogAsync(SerialSessionDialogViewModel viewModel)
            => Task.FromResult<SerialSessionDialogResult?>(null);

        public Task<string?> PickSaveFilePathAsync(string suggestedFileName) => Task.FromResult<string?>(null);

        public Task<string?> PickOpenFilePathAsync(string title, IReadOnlyList<string>? patterns = null)
            => Task.FromResult<string?>(null);
    }

    #endregion
}
