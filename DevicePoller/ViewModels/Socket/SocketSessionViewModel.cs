using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Globalization;
using System.Text;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Messaging;
using DevicePoller.Core.Socket;
using DevicePoller.Converters;
using DevicePoller.Localization;
using DevicePoller.Services;
using Avalonia.Media;
using DevicePoller.ViewModels.Base;
using DevicePoller.ViewModels.Serial;

namespace DevicePoller.ViewModels.Socket;

/// <summary>网络调试日志条目（不可变展示数据）</summary>
public sealed class SocketLogEntry
{
    /// <summary>创建日志条目（isSystem 表示非收发的提示信息，isFromScript 表示脚本自动发出）</summary>
    public SocketLogEntry(DateTimeOffset time, bool isIncoming, string remote, string content, bool isSystem = false, bool useHex = false, bool isFromScript = false, string? directionOverride = null, TextEncodingKind textEncoding = TextEncodingKind.Utf8, byte[]? rawBytes = null)
    {
        Time = time;
        IsIncoming = isIncoming;
        Remote = remote;
        Content = content;
        IsSystem = isSystem;
        UseHex = useHex;
        TextEncoding = textEncoding;
        RawBytes = rawBytes ?? [];
        IsFromScript = isFromScript;
        DirectionOverride = directionOverride;
    }

    /// <summary>记录时间</summary>
    public DateTimeOffset Time { get; }

    /// <summary>时间文本（年月日时分秒毫秒）</summary>
    public string TimeText => Time.ToString("yyyy-MM-dd HH:mm:ss.fff");

    /// <summary>是否接收方向（false 为发送）</summary>
    public bool IsIncoming { get; }

    /// <summary>是否为系统提示条目（连接失败、格式错误等）</summary>
    public bool IsSystem { get; }

    /// <summary>是否为脚本自动发出（定时发送/自动回复，展示专用样式与标签）</summary>
    public bool IsFromScript { get; }

    /// <summary>方向标签覆盖（脚本自动发出时区分自动回复/自动发送）</summary>
    public string? DirectionOverride { get; }

    /// <summary>内容是否按十六进制展示（系统消息无模式）</summary>
    public bool UseHex { get; }

    /// <summary>文本模式下的字符编码</summary>
    public TextEncodingKind TextEncoding { get; }

    /// <summary>方向标签文字（随创建时语言，历史条目不刷新）</summary>
    public string DirectionLabel => IsSystem
        ? string.Empty
        : DirectionOverride ?? LangStrings.Get(IsIncoming ? "Socket_TagIncoming" : "Socket_TagOutgoing");

    /// <summary>方向符号（接收显示 ←，发送显示 →）</summary>
    public string DirectionText => IsIncoming ? "←" : "→";

    /// <summary>内容模式标签（十六进制/文本，系统消息为空）</summary>
    public string ModeLabel => IsSystem
        ? string.Empty
        : UseHex
            ? LangStrings.Get("Socket_TagHex")
            : TextEncoding switch
            {
                TextEncodingKind.Gbk => "GBK",
                TextEncodingKind.Ascii => "ASCII",
                _ => "UTF-8",
            };

    /// <summary>是否显示内容模式标签（系统消息无模式）</summary>
    public bool HasMode => !IsSystem;

    /// <summary>对端地址</summary>
    public string Remote { get; }

    /// <summary>内容文本（按会话编码显示）</summary>
    public string Content { get; }

    /// <summary>原始接收字节（仅底层接收条目携带，供二进制实时落盘使用）</summary>
    public byte[] RawBytes { get; }

    /// <summary>导出为单行文本日志（供实时落盘使用）</summary>
    public string FormatLogLine() => IsSystem
        ? $"[{TimeText}] {Content}"
        : $"[{TimeText}] {DirectionText} [{Remote}] [{ModeLabel}] {Content}";

    /// <summary>是否有对端地址（系统提示条目为 false）</summary>
    public bool HasRemote => !string.IsNullOrEmpty(Remote);
}

/// <summary>TCP 服务端已连接客户端条目</summary>
public sealed class SocketClientItem
{
    /// <summary>创建客户端条目（isAllClients 表示全部客户端选项）</summary>
    public SocketClientItem(string id, string display, bool isAllClients = false)
    {
        Id = id;
        Display = display;
        IsAllClients = isAllClients;
    }

    /// <summary>客户端标识（全部客户端为空，广播发送）</summary>
    public string Id { get; }

    /// <summary>是否为全部客户端选项</summary>
    public bool IsAllClients { get; }

    /// <summary>显示文本（远端地址）</summary>
    public string Display { get; }
}

/// <summary>脚本抽屉页签</summary>
public enum SocketScriptDrawerTab
{
    /// <summary>快捷指令</summary>
    Quick,

    /// <summary>脚本管理</summary>
    Manage,
}

/// <summary>
/// 单个网络调试会话：启停、收发与日志
/// 连接参数（类型、地址、端口）在创建时确定且不可更改，仅发送行为参数（十六进制）可调
/// </summary>
public partial class SocketSessionViewModel : LocalizationAwareViewModelBase, IAsyncDisposable
{
    #region 字段与构造

    /// <summary>接收区最多保留的日志条数</summary>
    private const int MaxLogCount = 1000;

    /// <summary>定时脚本间隔下限毫秒</summary>
    private const int MinScriptIntervalMs = 100;

    /// <summary>文件分块发送的块大小</summary>
    private const int FileSendChunkSize = 1024;

    /// <summary>收发日志落盘文件（复用应用日志目录）</summary>
    private const string LogFilePath = "logs/SocketDebug.log";

    private readonly ISocketSessionFactory _factory;
    private readonly IToastService _toastService;
    private readonly IClipboardService _clipboardService;
    private readonly IDialogService? _dialogService;
    private readonly Action<Action> _dispatchToUi;
    private readonly object _fileLock = new();
    private DevicePoller.ViewModels.Serial.SerialFileLogger? _liveLogger;
    private CancellationTokenSource? _fileSendCts;
    private ISocketSession? _session;
    private readonly List<TimedScriptRun> _timedRuns = [];

    /// <summary>从工程配置恢复会话</summary>
    public SocketSessionViewModel(
        ISocketSessionFactory factory,
        SocketSessionConfig config,
        IToastService? toastService = null,
        IClipboardService? clipboardService = null,
        IDialogService? dialogService = null,
        Action<Action>? dispatchToUi = null)
    {
        _factory = factory;
        _toastService = toastService ?? NullToastService.Instance;
        _clipboardService = clipboardService ?? NullClipboardService.Instance;
        _dialogService = dialogService;
        _dispatchToUi = dispatchToUi ?? DefaultDispatchToUi;
        LogEntries.CollectionChanged += OnLogEntriesCollectionChanged;
        ScriptForm.SaveRequested += OnScriptFormSave;
        ScriptForm.CancelRequested += OnScriptFormCancel;
        QuickCommands.CollectionChanged += (_, _) => OnPropertyChanged(nameof(QuickCommandPlaceholder));
        foreach (var preset in config.PresetMessages)
        {
            AddScriptItem(SocketScriptItemViewModel.FromConfig(preset));
        }
        Name = config.Name;
        Group = config.Group;
        Kind = config.Settings.Kind;
        Host = config.Settings.Host;
        Port = config.Settings.Port;
        LocalHost = config.Settings.LocalHost;
        LocalPort = config.Settings.LocalPort;
        RemoteHost = config.Settings.RemoteHost;
        RemotePort = config.Settings.RemotePort;
        UseHex = config.Settings.UseHex;
        TextEncoding = config.Settings.TextEncoding;
        ChecksumMode = config.Settings.ChecksumMode;
        TerminatorMode = config.Settings.TerminatorMode;
        CustomSuffix = config.Settings.CustomSuffix;
        RefreshStatus();
    }

    #endregion

    #region 会话参数（创建后只读）

    /// <summary>会话显示名</summary>
    public string Name { get; }

    /// <summary>所属分组名（空表示未分组）</summary>
    public string Group { get; }

    /// <summary>会话类型</summary>
    public SocketSessionKind Kind { get; }

    /// <summary>TCP：主机地址（服务端为监听地址，客户端为远端地址）</summary>
    public string Host { get; }

    /// <summary>TCP：端口（服务端为监听端口，客户端为远端端口）</summary>
    public int Port { get; }

    /// <summary>UDP：本机绑定主机地址</summary>
    public string LocalHost { get; }

    /// <summary>UDP：本机绑定端口</summary>
    public int LocalPort { get; }

    /// <summary>UDP：发送目标主机地址</summary>
    public string RemoteHost { get; }

    /// <summary>UDP：发送目标端口</summary>
    public int RemotePort { get; }

    /// <summary>会话类型显示名（随语言热切换刷新）</summary>
    public string KindDisplay => LangStrings.Get(Kind switch
    {
        SocketSessionKind.TcpServer => "Socket_KindTcpServer",
        SocketSessionKind.TcpClient => "Socket_KindTcpClient",
        _ => "Socket_KindUdp",
    });

    /// <summary>会话目标摘要（列表展示）</summary>
    public string TargetDisplay => Kind switch
    {
        SocketSessionKind.TcpServer => $"{Host}:{Port}",
        SocketSessionKind.TcpClient => $"{Host}:{Port}",
        _ => $"{LocalPort} → {RemoteHost}:{RemotePort}",
    };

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

    /// <summary>是否为 TCP 服务端（显示客户端下拉）</summary>
    public bool IsServerKind => Kind == SocketSessionKind.TcpServer;

    /// <summary>启动按钮文本（服务端为启动，其余为连接）</summary>
    public string StartButtonText => LangStrings.Get(IsServerKind ? "Socket_Start" : "Conn_Connect");

    /// <summary>关闭按钮文本（服务端为关闭，其余为断开）</summary>
    public string StopButtonText => LangStrings.Get(IsServerKind ? "Socket_ServerStop" : "Conn_Disconnect");

    /// <summary>是否为 TCP 客户端</summary>
    public bool IsClientKind => Kind == SocketSessionKind.TcpClient;

    #endregion

    #region 可观察属性

    /// <summary>收发内容按十六进制解析与显示（随工程保存，运行时可调）</summary>
    [ObservableProperty]
    public partial bool UseHex { get; set; }

    /// <summary>文本收发字符编码（默认 UTF-8，切换后仅对后续收发生效，随工程保存）</summary>
    [ObservableProperty]
    public partial TextEncodingKind TextEncoding { get; set; } = TextEncodingKind.Utf8;

    partial void OnTextEncodingChanged(TextEncodingKind value) => RaiseProjectChanged();

    /// <summary>发送成功后清空输入框（临时选择，默认关闭，不持久化）</summary>
    [ObservableProperty]
    public partial bool ClearInputAfterSend { get; set; }

    /// <summary>发送附加校验模式（随工程保存）</summary>
    [ObservableProperty]
    public partial SendChecksumMode ChecksumMode { get; set; }

    /// <summary>发送附加结束符模式（随工程保存）</summary>
    [ObservableProperty]
    public partial SendTerminatorMode TerminatorMode { get; set; }

    /// <summary>发送自定义尾串（按当前编码模式解析，随工程保存）</summary>
    [ObservableProperty]
    public partial string CustomSuffix { get; set; } = string.Empty;

    /// <summary>是否有自定义尾串（控制清除按钮显示）</summary>
    public bool HasCustomSuffix => !string.IsNullOrEmpty(CustomSuffix);

    /// <summary>发送选项是否有非默认设置（控制发送栏摘要显示）</summary>
    public bool HasCustomSendOptions
        => UseHex || ClearInputAfterSend || ChecksumMode != SendChecksumMode.None || TerminatorMode != SendTerminatorMode.None || HasCustomSuffix;

    /// <summary>发送选项摘要：非默认的十六进制模式 / 发送后清除输入 / 校验 / 结束符 / 自定义尾串，用" / "连接，全部默认时为空</summary>
    public string SendOptionsSummary
    {
        get
        {
            List<string> parts = [];
            if (UseHex)
            {
                parts.Add(LangStrings.Get("Socket_UseHex"));
            }

            if (ClearInputAfterSend)
            {
                parts.Add(LangStrings.Get("Socket_ClearAfterSend"));
            }

            if (ChecksumMode != SendChecksumMode.None)
            {
                parts.Add(SendChecksumDisplayConverter.Instance.Convert(ChecksumMode, typeof(string), null, CultureInfo.CurrentCulture) as string ?? string.Empty);
            }

            if (TerminatorMode != SendTerminatorMode.None)
            {
                parts.Add(SendTerminatorDisplayConverter.Instance.Convert(TerminatorMode, typeof(string), null, CultureInfo.CurrentCulture) as string ?? string.Empty);
            }

            if (HasCustomSuffix)
            {
                parts.Add(LangStrings.Format("Mobile_CustomSuffixSummary", CustomSuffix));
            }

            return string.Join(" / ", parts);
        }
    }

    // 显示文案复用下拉框的转换器，避免资源键映射两处维护
    partial void OnUseHexChanged(bool value) => RefreshSendOptionsSummary();

    partial void OnClearInputAfterSendChanged(bool value) => RefreshSendOptionsSummary();

    partial void OnChecksumModeChanged(SendChecksumMode value) => RefreshSendOptionsSummary();

    partial void OnTerminatorModeChanged(SendTerminatorMode value) => RefreshSendOptionsSummary();

    /// <summary>刷新发送栏摘要及其可见性</summary>
    private void RefreshSendOptionsSummary()
    {
        OnPropertyChanged(nameof(HasCustomSendOptions));
        OnPropertyChanged(nameof(SendOptionsSummary));
    }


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

    /// <summary>会话是否正在运行</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusBrush))]
    public partial bool IsRunning { get; set; }

    /// <summary>状态文案（未运行 / 监听 / 已连接 / 已绑定）</summary>
    [ObservableProperty]
    public partial string StatusText { get; set; }

    /// <summary>TCP 服务端已连接客户端列表（仅服务端会话使用）</summary>
    public ObservableCollection<SocketClientItem> Clients { get; } = [];

    /// <summary>当前定向发送的客户端（null 表示广播给全部客户端）</summary>
    [ObservableProperty]
    public partial SocketClientItem? SelectedClient { get; set; }

    /// <summary>接收日志条目列表</summary>
    public ObservableCollection<SocketLogEntry> LogEntries { get; } = [];

    /// <summary>过滤后的日志视图（内容搜索与客户端过滤共用）</summary>
    public ObservableCollection<SocketLogEntry> FilteredLogEntries { get; } = [];

    /// <summary>内容搜索关键字（空表示不过滤）</summary>
    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    /// <summary>客户端过滤选项（null 表示全部）</summary>
    [ObservableProperty]
    public partial SocketClientItem? FilterClient { get; set; }

    /// <summary>是否暂停接收区自动滚动（暂停期间后台照常接收不丢数据）</summary>
    [ObservableProperty]
    public partial bool PauseAutoScroll { get; set; }

    /// <summary>是否开启实时日志落盘</summary>
    [ObservableProperty]
    public partial bool IsFileLogging { get; set; }

    /// <summary>实时日志落盘路径</summary>
    [ObservableProperty]
    public partial string FileLogPath { get; set; } = string.Empty;

    /// <summary>是否正在分块发送文件</summary>
    [ObservableProperty]
    public partial bool IsSendingFile { get; set; }

    /// <summary>文件发送进度（0~100）</summary>
    [ObservableProperty]
    public partial double FileSendProgress { get; set; }

    /// <summary>是否有搜索关键字（控制清除按钮显示）</summary>
    public bool HasSearchText => !string.IsNullOrEmpty(SearchText);

    /// <summary>脚本条目列表（定时 / 自动回复脚本；快捷指令另见 <see cref="QuickCommands"/>）</summary>
    public ObservableCollection<SocketScriptItemViewModel> Scripts { get; } = [];

    /// <summary>快捷指令列表（手动发送的 <see cref="DebugScriptType.Manual"/> 条目，与脚本分开展示）</summary>
    public ObservableCollection<SocketScriptItemViewModel> QuickCommands { get; } = [];

    /// <summary>移动端快捷指令下拉框当前选中的条目（发送 / 编辑 / 删除的对象）</summary>
    [ObservableProperty]
    public partial SocketScriptItemViewModel? SelectedQuickCommand { get; set; }

    /// <summary>快捷指令下拉框的占位文案：没有快捷指令时提示新建入口，否则提示选择（列表增减时刷新）</summary>
    public string QuickCommandPlaceholder => QuickCommands.Count == 0
        ? LangStrings.Get("Mobile_QuickCommandEmptyHint")
        : LangStrings.Get("Mobile_QuickCommandPick");

    /// <summary>抽屉当前页签（快捷指令/脚本管理）</summary>
    [ObservableProperty]
    public partial SocketScriptDrawerTab ActiveDrawerTab { get; set; } = SocketScriptDrawerTab.Quick;

    /// <summary>侧栏表单（新建与编辑共用）</summary>
    public SocketScriptFormViewModel ScriptForm { get; } = new();

    /// <summary>当前编辑的脚本（null 表示新建）</summary>
    public SocketScriptItemViewModel? EditingScript { get; set; }

    /// <summary>快捷指令新增草稿（快捷指令页内联表单）</summary>
    public QuickCommandDraftViewModel QuickDraft { get; } = new();

    /// <summary>脚本发生变化（由外壳订阅并自动保存工程）</summary>
    public event EventHandler? ProjectChanged;

    /// <summary>状态指示颜色（运行绿色，停止灰色）</summary>
    public IBrush StatusBrush => IsRunning ? Brushes.MediumSeaGreen : Brushes.Gray;

    #endregion

    #region 命令

    /// <summary>启动会话（监听 / 连接 / 绑定）</summary>
    [RelayCommand]
    private async Task StartSessionAsync()
    {
        if (_session is not null)
        {
            return;
        }

        var session = _factory.Create(Kind, BuildSettings());
        session.DataReceived += OnSessionDataReceived;
        session.StateChanged += OnSessionStateChanged;
        try
        {
            await session.StartAsync();
        }
        catch (Exception ex)
        {
            session.DataReceived -= OnSessionDataReceived;
            session.StateChanged -= OnSessionStateChanged;
            await session.DisposeAsync();
            Serilog.Log.ForContext<SocketSessionViewModel>().Error(ex, "Socket 会话启动失败 会话={Session} 类型={Kind}", Name, Kind);
            IsRunning = false;
            RefreshStatus();
            AddSystemLog(string.Format(
                System.Globalization.CultureInfo.CurrentCulture,
                "{0}: {1}",
                LangStrings.Get("Socket_LogConnectFailed"),
                ex.Message));
            return;
        }

        _session = session;
        IsRunning = true;
        RefreshStatus();
        Clients.Insert(0, new SocketClientItem(string.Empty, LangStrings.Get("Socket_AllClients"), isAllClients: true));
        SelectedClient = Clients[0];
        FilterClient = Clients[0];
        StartEnabledScripts();
    }

    /// <summary>停止会话</summary>
    [RelayCommand]
    private async Task StopSessionAsync()
    {
        var session = _session;
        if (session is null)
        {
            return;
        }

        _session = null;
        IsRunning = false;
        Clients.Clear();
        SelectedClient = null;
        FilterClient = null;
        StopAllScripts();
        // 文件分块发送依赖活动会话，停止前先取消，避免继续向已释放的会话写入
        CancelSendFile();
        try
        {
            await session.StopAsync();
        }
        catch
        {
            // 停止失败（如底层连接已断开）不影响会话切换到停止态
        }

        session.DataReceived -= OnSessionDataReceived;
        session.StateChanged -= OnSessionStateChanged;
        await session.DisposeAsync();
        RefreshStatus();
    }

    /// <summary>发送发送区内容</summary>
    [RelayCommand]
    private async Task SendAsync()
    {
        await SendCurrentAsync();
    }

    /// <summary>清空接收区日志</summary>
    [RelayCommand]
    private void ClearLog()
    {
        LogEntries.Clear();
    }

    /// <summary>选择本地文件按原始字节流分块发送（不附加校验 / 结束符；经选择器返回的流读取，兼容 Android 的 content://）</summary>
    [RelayCommand]
    private async Task SendFileAsync()
    {
        if (_session is null)
        {
            _toastService.ShowError(LangStrings.Get("Socket_LogNotStarted"));
            return;
        }

        if (IsSendingFile || _dialogService is null)
        {
            return;
        }

        var picked = await _dialogService.OpenReadFileAsync(LangStrings.Get("Serial_PickSendFile"));
        if (picked is not { } file)
        {
            return;
        }

        await SendFileStreamAsync(file.Stream, file.Name);
    }

    /// <summary>按已打开的只读流分块发送（便于单元测试直接调用）；流在本方法内释放</summary>
    public async Task SendFileStreamAsync(Stream stream, string displayName)
    {
        var session = _session;
        if (session is null)
        {
            await stream.DisposeAsync();
            return;
        }

        CancelSendFile();
        var cts = new CancellationTokenSource();
        _fileSendCts = cts;
        IsSendingFile = true;
        FileSendProgress = 0;
        var sentBytes = 0L;
        try
        {
            await using (stream.ConfigureAwait(true))
            {
                var totalBytes = stream.CanSeek ? stream.Length : -1;
                var buffer = new byte[FileSendChunkSize];
                while (true)
                {
                    var read = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), cts.Token).ConfigureAwait(true);
                    if (read <= 0)
                    {
                        break;
                    }

                    // 每块独立分配，避免传输层异步持有缓冲区时被下一块覆盖
                    await session.SendAsync(buffer.AsSpan(0, read).ToArray(), GetCurrentTargetId(), cts.Token).ConfigureAwait(true);
                    sentBytes += read;
                    FileSendProgress = totalBytes > 0 ? Math.Min(100, sentBytes * 100.0 / totalBytes) : 100;
                }
            }

            FileSendProgress = 100;
            AddSystemLog(LangStrings.Format("Serial_LogFileSent", displayName, sentBytes));
        }
        catch (OperationCanceledException)
        {
            AddSystemLog(LangStrings.Get("Serial_LogFileSendCancelled"));
        }
        catch (Exception ex)
        {
            AddSystemLog(LangStrings.Format("Serial_LogSendFailed", ex.Message));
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
    private void CancelSendFile()
    {
        try
        {
            _fileSendCts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // 发送已结束并释放取消源
        }
    }

    /// <summary>开关实时日志落盘（.bin 按原始 RX 流写入，其他后缀按格式化文本写入）</summary>
    [RelayCommand]
    private async Task ToggleFileLoggingAsync()
    {
        if (IsFileLogging)
        {
            await StopFileLoggingAsync();
            return;
        }

        // 经选择器返回的流写入：Android 上选择器给的是 content://，取本地路径会静默失败
        var suggested = $"socket_{DateTime.Now:yyyyMMdd_HHmmss}.log";
        var stream = _dialogService is null
            ? null
            : await _dialogService.OpenSaveFileAsync(suggested, "log", LangStrings.Get("Serial_LogFileType"), ["*.log", "*.txt", "*.bin"]);
        if (stream is null)
        {
            return;
        }

        // 桌面桥接实现返回文件流，可取到真实路径（含用户改写的扩展名）；平台选择器返回的流只知建议文件名
        var actualPath = (stream as FileStream)?.Name ?? suggested;
        await StartFileLoggingAsync(stream, actualPath);
    }

    /// <summary>按指定路径启动实时日志落盘（便于单元测试直接调用）</summary>
    public async Task StartFileLoggingAsync(string path)
    {
        await StopFileLoggingAsync();
        var binaryMode = path.EndsWith(".bin", StringComparison.OrdinalIgnoreCase);
        try
        {
            _liveLogger = new SerialFileLogger(path, binaryMode, OnLiveLoggerWriteError);
            FileLogPath = path;
            IsFileLogging = true;
        }
        catch (Exception ex)
        {
            Serilog.Log.ForContext<SocketSessionViewModel>().Warning(ex, "实时落盘启动失败 会话={Session}", Name);
            FileLogPath = string.Empty;
            IsFileLogging = false;
            _toastService.ShowError(LangStrings.Format("Serial_ErrFileLoggingFailed", ex.Message));
        }
    }

    /// <summary>按已打开的可写流启动实时日志落盘；displayName 为界面展示用（路径或选择器返回的文件名）</summary>
    public async Task StartFileLoggingAsync(Stream stream, string displayName)
    {
        await StopFileLoggingAsync();
        var binaryMode = displayName.EndsWith(".bin", StringComparison.OrdinalIgnoreCase);
        try
        {
            _liveLogger = new SerialFileLogger(stream, binaryMode, OnLiveLoggerWriteError);
            FileLogPath = displayName;
            IsFileLogging = true;
        }
        catch (Exception ex)
        {
            Serilog.Log.ForContext<SocketSessionViewModel>().Warning(ex, "实时落盘启动失败 会话={Session}", Name);
            FileLogPath = string.Empty;
            IsFileLogging = false;
            _toastService.ShowError(LangStrings.Format("Serial_ErrFileLoggingFailed", ex.Message));
        }
    }

    /// <summary>停止实时日志落盘并刷盘关闭</summary>
    public async Task StopFileLoggingAsync()
    {
        var logger = _liveLogger;
        _liveLogger = null;
        IsFileLogging = false;
        FileLogPath = string.Empty;
        if (logger is not null)
        {
            await logger.DisposeAsync();
        }
    }

    /// <summary>落盘写入异常时自动安全关闭并提示（不影响正常收发）</summary>
    private void OnLiveLoggerWriteError(string error)
    {
        Serilog.Log.ForContext<SocketSessionViewModel>().Warning("实时落盘写入失败，已停止落盘 会话={Session} 原因={Error}", Name, error);
        _dispatchToUi(() =>
        {
            _ = StopFileLoggingAsync();
            _toastService.ShowError(LangStrings.Format("Serial_ErrFileLoggingFailed", error));
        });
    }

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

    /// <summary>导出当前显示的通讯内容（跟随搜索与客户端过滤）到文本文件</summary>
    [RelayCommand]
    private async Task ExportLogAsync()
    {
        if (FilteredLogEntries.Count == 0)
        {
            _toastService.ShowError(LangStrings.Get("Socket_LogExportEmpty"));
            return;
        }

        if (_dialogService is null)
        {
            _toastService.ShowError(LangStrings.Get("Socket_LogExportFailed"));
            return;
        }

        var fileName = LangStrings.Format(
            "Socket_LogExportFileName",
            Name,
            DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture));
        // 经选择器返回的流写入：Android 上选择器给的是 content://，取本地路径会静默失败
        await using (var stream = await _dialogService.OpenSaveFileAsync(fileName, "txt", LangStrings.Get("Socket_TextFileType"), ["*.txt"]))
        {
            if (stream is null)
            {
                return;
            }

            try
            {
                // 制表符分隔：时间、方向、地址、内容，便于查看或粘贴到表格
                var builder = new StringBuilder();
                foreach (var entry in FilteredLogEntries)
                {
                    builder.Append(entry.TimeText).Append('\t');
                    if (entry.IsSystem)
                    {
                        builder.Append("\t\t");
                    }
                    else
                    {
                        builder.Append(entry.DirectionLabel).Append('\t').Append(entry.Remote).Append('\t');
                    }

                    builder.AppendLine(entry.Content);
                }

                // 不带 BOM 的 UTF-8，与 File.WriteAllTextAsync 一致
                await using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), leaveOpen: true);
                await writer.WriteAsync(builder.ToString());
                await writer.FlushAsync();
            }
            catch (Exception ex)
            {
                _toastService.ShowError(LangStrings.Get("Socket_LogExportFailed") + ": " + ex.Message);
                return;
            }
        }

        _toastService.ShowSuccess(LangStrings.Get("Socket_LogExported"));
    }

    /// <summary>切换抽屉页签（页签按钮命令）</summary>
    [RelayCommand]
    private void SetDrawerTab(string tab)
    {
        if (Enum.TryParse(tab, ignoreCase: true, out SocketScriptDrawerTab result))
        {
            ActiveDrawerTab = result;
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

    /// <summary>打开侧栏表单新建脚本</summary>
    [RelayCommand]
    private void OpenAddScriptForm()
    {
        ScriptForm.ResetToNew();
        EditingScript = null;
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

        ScriptForm.LoadFrom(script);
        EditingScript = script;
        ActiveDrawerTab = SocketScriptDrawerTab.Manage;
    }

    /// <summary>表单保存请求：校验通过后新建或回写并关闭抽屉</summary>
    private void OnScriptFormSave(object? sender, EventArgs e)
    {
        var errorKey = ScriptForm.Validate();
        if (errorKey is not null)
        {
            ScriptForm.ErrorMessage = LangStrings.Get(errorKey);
            return;
        }

        if (EditingScript is null)
        {
            var script = new SocketScriptItemViewModel();
            ScriptForm.ApplyTo(script);
            AddScriptItem(script);
            SyncTimedScript(script);
        }
        else
        {
            ScriptForm.ApplyTo(EditingScript);
            SyncTimedScripts();
        }

        RaiseProjectChanged();
        ScriptForm.ResetToNew();
        EditingScript = null;
    }

    /// <summary>表单取消请求：切回列表页</summary>
    /// <summary>表单取消请求：丢弃编辑内容并回到新建状态</summary>
    private void OnScriptFormCancel(object? sender, EventArgs e)
    {
        ScriptForm.ResetToNew();
        EditingScript = null;
    }

    /// <summary>删除脚本（确认后移除并停用其自动化）</summary>
    [RelayCommand]
    private async Task DeleteScriptAsync(SocketScriptItemViewModel? script)
    {
        if (script is null)
        {
            return;
        }

        if (_dialogService is not null
            && !await _dialogService.ShowConfirmAsync(
                LangStrings.Get("Socket_DeleteScript"),
                string.Format(CultureInfo.CurrentCulture, LangStrings.Get("Socket_DeleteScriptConfirm"), script.Name)))
        {
            return;
        }

        RemoveScriptItem(script);
        RaiseProjectChanged();
    }

    /// <summary>删除快捷指令（气泡内已确认，直接移除不再弹对话框）</summary>
    [RelayCommand]
    private void DeleteQuickCommand(SocketScriptItemViewModel? script)
    {
        if (script is null)
        {
            return;
        }

        RemoveScriptItem(script);
        RaiseProjectChanged();
    }

    /// <summary>把快捷指令草稿回写到已有条目（移动端编辑表单保存；校验失败时把错误留在草稿上）</summary>
    [RelayCommand]
    private void UpdateQuickCommand(SocketScriptItemViewModel? script)
    {
        if (script is null)
        {
            return;
        }

        var errorKey = QuickDraft.Validate();
        if (errorKey is not null)
        {
            QuickDraft.ErrorMessage = LangStrings.Get(errorKey);
            return;
        }

        script.Name = QuickDraft.Name.Trim();
        script.Content = QuickDraft.Content;
        script.UseHex = QuickDraft.UseHex;
        script.TextEncoding = QuickDraft.TextEncoding;
        script.ChecksumMode = QuickDraft.ChecksumMode;
        script.TerminatorMode = QuickDraft.TerminatorMode;
        RaiseProjectChanged();
        QuickDraft.Reset();
    }

    /// <summary>删除快捷指令前弹确认框（移动端菜单入口；无对话框服务时直接删除）</summary>
    [RelayCommand]
    private async Task ConfirmDeleteQuickCommandAsync(SocketScriptItemViewModel? script)
    {
        if (script is null)
        {
            return;
        }

        if (_dialogService is not null
            && !await _dialogService.ShowConfirmAsync(
                LangStrings.Get("Mobile_DeleteQuickCommand"),
                LangStrings.Get("Script_DeleteQuickConfirm")))
        {
            return;
        }

        RemoveScriptItem(script);
        RaiseProjectChanged();
    }

    /// <summary>手动发送脚本内容（发送区输入框不受影响）</summary>
    [RelayCommand]
    private async Task SendScriptAsync(SocketScriptItemViewModel? script)
    {
        if (script is null)
        {
            return;
        }

        await SendScriptCoreAsync(script, GetCurrentTargetId(), CurrentTargetDisplay, isAutoReply: false, showError: true);
    }
    /// <summary>清空搜索关键字</summary>
    [RelayCommand]
    private void ClearSearch()
    {
        SearchText = string.Empty;
    }

    /// <summary>清空自定义尾串</summary>
    [RelayCommand]
    private void ClearCustomSuffix()
    {
        CustomSuffix = string.Empty;
    }

    /// <summary>复制指定日志条目的消息内容到剪贴板</summary>
    [RelayCommand]
    private void CopyLogEntry(SocketLogEntry? entry)
    {
        if (entry is null)
        {
            return;
        }

        _clipboardService.SetText(entry.Content);
        _toastService.ShowSuccess(LangStrings.Get("Socket_Copied"));
    }

    #endregion

    #region 私有方法

    /// <summary>按会话参数组装启动配置</summary>
    private SocketSessionSettings BuildSettings() => new()
    {
        Kind = Kind,
        Host = Host,
        Port = Port,
        LocalHost = LocalHost,
        LocalPort = LocalPort,
        RemoteHost = RemoteHost,
        RemotePort = RemotePort,
        UseHex = UseHex,
        ChecksumMode = ChecksumMode,
        TerminatorMode = TerminatorMode,
        CustomSuffix = CustomSuffix,
    };

    /// <summary>运行中的目标地址摘要（状态栏显示）</summary>
    private string BuildTargetText() => Kind switch
    {
        // UDP 的目标是对端地址，而不是本机绑定地址
        SocketSessionKind.Udp => $"{RemoteHost}:{RemotePort}",
        _ => $"{Host}:{Port}",
    };

    /// <summary>刷新状态文案（随语言与运行状态）</summary>
    private void RefreshStatus()
    {
        if (!IsRunning)
        {
            StatusText = LangStrings.Get("Socket_StatusStopped");
            return;
        }

        StatusText = LangStrings.Get(Kind switch
        {
            SocketSessionKind.TcpServer => "Socket_StatusListening",
            SocketSessionKind.TcpClient => "Socket_StatusConnected",
            _ => "Socket_StatusBound",
        });
    }

    /// <summary>发送当前发送区内容（手动与定时共用）</summary>
    private async Task SendCurrentAsync()
    {
        var session = _session;
        if (session is null)
        {
            _toastService.ShowError(LangStrings.Get("Socket_LogNotStarted"));
            return;
        }

        if (!MessageDataEncoder.TryParse(InputText, UseHex, TextEncoding, out var data))
        {
            _toastService.ShowError(LangStrings.Get("Socket_LogHexInvalid"));
            return;
        }

        if (data.Length == 0)
        {
            return;
        }

        if (!SendSuffixBuilder.TryBuild(data, ChecksumMode, TerminatorMode, CustomSuffix, UseHex, TextEncoding, out var sendData, out var suffixErrorKey))
        {
            _toastService.ShowError(LangStrings.Get(suffixErrorKey));
            return;
        }

        try
        {
            await session.SendAsync(sendData, GetCurrentTargetId());
        }
        catch (Exception ex)
        {
            Serilog.Log.ForContext<SocketSessionViewModel>().Warning(ex, "发送失败 会话={Session} 字节数={Bytes}", Name, sendData.Length);
            _toastService.ShowError(ex.Message);
            return;
        }

        AddLog(true, CurrentTargetDisplay, MessageDataEncoder.ToDisplayText(sendData, UseHex, TextEncoding), UseHex, TextEncoding);
        if (ClearInputAfterSend)
        {
            InputText = string.Empty;
        }
    }

    /// <summary>底层接收数据回调（IO 线程，调度回 UI 线程展示）</summary>
    private void OnSessionDataReceived(object? sender, SocketDataReceivedEventArgs e)
    {
        var useHex = UseHex;
        var encoding = TextEncoding;
        var content = MessageDataEncoder.ToDisplayText(e.Data, useHex, encoding);
        _dispatchToUi(() =>
        {
            AddLog(false, e.RemoteEndPoint, content, useHex, encoding, e.Data);
            CheckAutoReply(e);
        });
    }

    /// <summary>底层状态变化回调（IO 线程，调度回 UI 线程处理）</summary>
    private void OnSessionStateChanged(object? sender, SocketStateChangedEventArgs e)
    {
        _dispatchToUi(() => HandleStateChanged(e));
    }

    /// <summary>处理连接状态变化（客户端列表维护与日志）</summary>
    private void HandleStateChanged(SocketStateChangedEventArgs e)
    {
        if (IsServerKind && e.ClientId is not null)
        {
            var client = Clients.FirstOrDefault(c => c.Id == e.ClientId);
            if (e.IsConnected && client is null)
            {
                Clients.Add(new SocketClientItem(e.ClientId, e.Message));
            }
            else if (!e.IsConnected && client is not null)
            {
                if (SelectedClient == client)
                {
                    SelectedClient = null;
                }

                if (FilterClient == client)
                {
                    FilterClient = null;
                }

                Clients.Remove(client);
            }
        }

        var logKey = IsServerKind
            ? (e.ClientId is not null
                ? (e.IsConnected ? "Socket_LogClientConnected" : "Socket_LogClientDisconnected")
                : (e.IsConnected ? "Socket_LogServerStarted" : "Socket_LogServerStopped"))
            : (e.IsConnected ? "Socket_LogConnected" : "Socket_LogDisconnected");
        // 客户端上下线为整句内容（地址并入句子），其余仍拆分显示地址
        var content = IsServerKind && e.ClientId is not null
            ? LangStrings.Format(logKey, e.Message)
            : LangStrings.Get(logKey);
        AddSystemLog(content);
    }

    /// <summary>追加一条收发日志（含落盘）</summary>
    private void AddLog(bool isOutgoing, string remote, string content, bool? useHex = null, TextEncodingKind? textEncoding = null, byte[]? rawBytes = null)
    {
        var entry = new SocketLogEntry(DateTimeOffset.Now, !isOutgoing, remote, content, useHex: useHex ?? UseHex, textEncoding: textEncoding ?? TextEncoding, rawBytes: rawBytes);
        LogEntries.Add(entry);
        while (LogEntries.Count > MaxLogCount)
        {
            LogEntries.RemoveAt(0);
        }

        AppendLogFile(entry);
        AppendLiveLog(entry);
    }

    /// <summary>追加一条系统提示日志（无收发方向，样式中性）</summary>
    private void AddSystemLog(string message, string remote = "")
    {
        var entry = new SocketLogEntry(DateTimeOffset.Now, true, remote, message, isSystem: true);
        LogEntries.Add(entry);
        while (LogEntries.Count > MaxLogCount)
        {
            LogEntries.RemoveAt(0);
        }

        AppendLogFile(entry);
        AppendLiveLog(entry);
    }

    /// <summary>定时脚本运行句柄</summary>
    private sealed class TimedScriptRun
    {
        /// <summary>运行的脚本</summary>
        public required SocketScriptItemViewModel Script { get; init; }

        /// <summary>UI 线程定时器</summary>
        public required DispatcherTimer Timer { get; init; }
    }

    /// <summary>把条目加入对应列表并挂接启用开关：手动条目进快捷指令列表，其余进脚本列表</summary>
    private void AddScriptItem(SocketScriptItemViewModel script)
    {
        script.EnabledChanged += OnScriptEnabledChanged;
        (script.IsAutomated ? Scripts : QuickCommands).Add(script);
    }

    /// <summary>把条目从所在列表移除并停用其自动化</summary>
    private void RemoveScriptItem(SocketScriptItemViewModel script)
    {
        var run = _timedRuns.FirstOrDefault(r => r.Script == script);
        if (run is not null)
        {
            StopTimedScript(run);
        }

        script.EnabledChanged -= OnScriptEnabledChanged;
        (script.IsAutomated ? Scripts : QuickCommands).Remove(script);
        if (ReferenceEquals(SelectedQuickCommand, script))
        {
            SelectedQuickCommand = null;
        }
    }

    /// <summary>脚本启用开关变化时实时启停其定时发送</summary>
    private void OnScriptEnabledChanged(object? sender, EventArgs e)
    {
        if (sender is not SocketScriptItemViewModel script)
        {
            return;
        }

        SyncTimedScript(script);
    }

    /// <summary>连接成功后启动全部已启用的定时脚本</summary>
    private void StartEnabledScripts() => SyncTimedScripts();

    /// <summary>停止全部定时脚本</summary>
    private void StopAllScripts()
    {
        foreach (var run in _timedRuns.ToArray())
        {
            StopTimedScript(run);
        }
    }

    /// <summary>启动定时脚本（防重复）</summary>
    private void StartTimedScript(SocketScriptItemViewModel script)
    {
        if (_timedRuns.Any(r => r.Script == script))
        {
            return;
        }

        var timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(Math.Max(script.IntervalMilliseconds, MinScriptIntervalMs)),
        };
        var run = new TimedScriptRun { Script = script, Timer = timer };
        timer.Tick += (_, _) => _ = RunTimedScriptAsync(run);
        _timedRuns.Add(run);
        timer.Start();
    }

    /// <summary>停止定时脚本</summary>
    private void StopTimedScript(TimedScriptRun run)
    {
        run.Timer.Stop();
        _timedRuns.Remove(run);
    }

    /// <summary>按脚本当前状态同步定时发送启停（已启用且会话运行中才启动）</summary>
    private void SyncTimedScript(SocketScriptItemViewModel script)
    {
        var run = _timedRuns.FirstOrDefault(r => r.Script == script);
        var shouldRun = script.Enabled && script.ScriptType == DebugScriptType.Timed && IsRunning;
        if (shouldRun)
        {
            // 重启以应用可能被编辑的间隔
            if (run is not null)
            {
                StopTimedScript(run);
            }

            StartTimedScript(script);
        }
        else if (run is not null)
        {
            StopTimedScript(run);
        }
    }

    /// <summary>定时到点发送脚本内容</summary>
    private async Task RunTimedScriptAsync(TimedScriptRun run)
    {
        await SendScriptCoreAsync(run.Script, GetCurrentTargetId(), CurrentTargetDisplay, isAutoReply: false);
    }

    /// <summary>检查启用中的自动回复脚本（首条命中即回复，配置的规则需全部命中）：服务端定向回复来源客户端，客户端 / UDP 会话回复到会话配置的对端</summary>
    private void CheckAutoReply(SocketDataReceivedEventArgs e)
    {
        foreach (var script in Scripts)
        {
            if (!script.Enabled || script.ScriptType != DebugScriptType.AutoReply)
            {
                continue;
            }

            // 内容匹配规则：配置了才参与，空内容视为未配置
            if (!string.IsNullOrWhiteSpace(script.MatchPattern)
                && !MessageScriptMatcher.Matches(e.Data, script.UseHex, script.MatchType, script.MatchPattern, script.TextEncoding))
            {
                continue;
            }

            // 分组匹配与长度匹配仅十六进制脚本支持
            if (script.UseHex)
            {
                if (!string.IsNullOrWhiteSpace(script.GroupMatchRules)
                    && (!MessageScriptMatcher.TryParseGroupRules(script.GroupMatchRules, out var groupRules)
                        || !MessageScriptMatcher.MatchesGroups(e.Data, groupRules)))
                {
                    continue;
                }

                if (script.MatchLengthEnabled && !MessageScriptMatcher.MatchesLength(e.Data, script.MatchLengthValue))
                {
                    continue;
                }
            }

            // 十六进制脚本按模板渲染回复内容（占位符取自接收数据），失败不回复并记录提示
            byte[] replyData;
            if (script.UseHex)
            {
                if (!MessageReplyTemplate.TryRender(script.Content, e.Data, out replyData))
                {
                    AddSystemLog(LangStrings.Get("Socket_LogReplyTemplateInvalid"));
                    continue;
                }
            }
            else if (!MessageDataEncoder.TryParse(script.Content, script.UseHex, script.TextEncoding, out replyData)
                || replyData.Length == 0)
            {
                continue;
            }

            _ = SendScriptCoreAsync(script, e.ClientId, e.RemoteEndPoint, isAutoReply: true, preparedData: replyData);
            break;
        }
    }

    /// <summary>发送脚本内容（手动/定时/自动回复共用；统一经过附加内容处理并记录日志）</summary>
    private async Task SendScriptCoreAsync(SocketScriptItemViewModel script, string? targetId, string remote, bool isAutoReply, bool showError = false, byte[]? preparedData = null)
    {
        var session = _session;
        if (session is null)
        {
            // 快捷指令自带解析模式，不校验会话模式匹配；未启动会话时明确提示
            _toastService.ShowError(LangStrings.Get("Socket_LogNotStarted"));
            return;
        }

        byte[] data;
        if (preparedData is not null)
        {
            // 自动回复模板已渲染为字节，直接使用
            data = preparedData;
        }
        else if (!MessageDataEncoder.TryParse(script.Content, script.UseHex, script.TextEncoding, out data))
        {
            // 内容无法按脚本自身模式解析（如十六进制模式下内容为普通文本）时明确提示
            if (showError)
            {
                _toastService.ShowError(LangStrings.Get("Socket_LogHexInvalid"));
            }

            return;
        }

        if (data.Length == 0)
        {
            return;
        }

        if (!SendSuffixBuilder.TryBuild(data, script.ChecksumMode, script.TerminatorMode, script.CustomSuffix, script.UseHex, script.TextEncoding, out var sendData, out var suffixErrorKey))
        {
            _toastService.ShowError(LangStrings.Get(suffixErrorKey));
            return;
        }

        try
        {
            await session.SendAsync(sendData, targetId);
        }
        catch
        {
            // 自动发送失败静默（连接异常已由手动链路与状态事件提示）
            return;
        }

        // 发送与日志展示均按脚本自身模式，而非当前会话模式；直接显示完整发送内容
        var directionKey = isAutoReply ? "Socket_DirAutoReply" : "Socket_DirAutoSend";
        AddScriptLog(remote, MessageDataEncoder.ToDisplayText(sendData, script.UseHex, script.TextEncoding), directionKey, script.UseHex, script.TextEncoding);
    }

    /// <summary>追加一条脚本自动发送日志（专属方向标签与样式）</summary>
    private void AddScriptLog(string remote, string content, string directionKey, bool useHex, TextEncodingKind textEncoding = TextEncodingKind.Utf8)
    {
        var entry = new SocketLogEntry(DateTimeOffset.Now, false, remote, content,
            useHex: useHex, isFromScript: true, directionOverride: LangStrings.Get(directionKey), textEncoding: textEncoding);
        LogEntries.Add(entry);
        while (LogEntries.Count > MaxLogCount)
        {
            LogEntries.RemoveAt(0);
        }

        AppendLogFile(entry);
        AppendLiveLog(entry);
    }

    /// <summary>当前定向发送目标（全部客户端映射为 null 广播）</summary>
    private string? GetCurrentTargetId()
        => SelectedClient is { IsAllClients: false } client ? client.Id : null;

    /// <summary>发送日志显示的对端：服务端显示所选客户端，客户端 / UDP 会话显示会话目标地址</summary>
    private string CurrentTargetDisplay => IsServerKind ? SelectedClient?.Display ?? BuildTargetText() : BuildTargetText();

    /// <summary>同步全部定时脚本启停（保存与连接后调用）</summary>
    private void SyncTimedScripts()
    {
        foreach (var script in Scripts)
        {
            SyncTimedScript(script);
        }
    }

    /// <summary>导出全部条目配置（快捷指令在前、脚本在后；保存工程时调用，恢复时按类型各归各列表）</summary>
    public List<SocketPresetMessageConfig> ExportScripts()
        => QuickCommands.Concat(Scripts).Select(script => script.ToConfig()).ToList();

    /// <summary>通知外壳保存工程</summary>
    private void RaiseProjectChanged() => ProjectChanged?.Invoke(this, EventArgs.Empty);

    /// <summary>应用退出或会话删除前安全停止并刷盘实时落盘</summary>
    public async ValueTask DisposeAsync()
    {
        var logger = _liveLogger;
        _liveLogger = null;
        IsFileLogging = false;
        if (logger is not null)
        {
            await logger.DisposeAsync();
        }
    }
    /// <summary>判断日志条目是否满足当前搜索与客户端过滤</summary>
    private bool MatchesFilter(SocketLogEntry entry)
    {
        var filterAddress = FilterClient is { IsAllClients: false } client ? client.Display : null;
        if (filterAddress is not null && !string.Equals(entry.Remote, filterAddress, StringComparison.Ordinal))
        {
            return false;
        }

        var search = SearchText?.Trim();
        if (!string.IsNullOrEmpty(search) && !entry.Content.Contains(search, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return true;
    }

    /// <summary>按当前条件重建过滤视图</summary>
    private void RefreshFilteredLogEntries()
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

    /// <summary>日志集合变更时增量同步过滤视图</summary>
    private void OnLogEntriesCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add when e.NewItems is [SocketLogEntry entry]:
                if (MatchesFilter(entry))
                {
                    FilteredLogEntries.Add(entry);
                }

                break;
            default:
                // 移除、清空等场景直接全量重建
                RefreshFilteredLogEntries();
                break;
        }
    }

    /// <summary>内容搜索关键字变化后刷新过滤视图并同步清除按钮状态</summary>
    partial void OnSearchTextChanged(string value)
    {
        RefreshFilteredLogEntries();
        OnPropertyChanged(nameof(HasSearchText));
    }

    /// <summary>客户端过滤变化后刷新过滤视图</summary>
    partial void OnFilterClientChanged(SocketClientItem? value) => RefreshFilteredLogEntries();

    /// <summary>自定义尾串变化后同步清除按钮状态</summary>
        /// <inheritdoc />
    protected override void DisposeCore()
    {
        CancelSendFile();
        var logger = _liveLogger;
        _liveLogger = null;
        if (logger is not null)
        {
            _ = logger.DisposeAsync();
        }
    }

    partial void OnCustomSuffixChanged(string value)
    {
        OnPropertyChanged(nameof(HasCustomSuffix));
        RefreshSendOptionsSummary();
    }
    /// <summary>把日志条目送入实时落盘通道（文本模式整行写入；二进制模式仅写 RX 原始字节）</summary>
    private void AppendLiveLog(SocketLogEntry entry)
    {
        var logger = _liveLogger;
        if (logger is null)
        {
            return;
        }

        if (logger.BinaryMode)
        {
            if (entry.IsIncoming && !entry.IsSystem && entry.RawBytes is { Length: > 0 })
            {
                logger.EnqueueBinary(entry.RawBytes);
            }

            return;
        }

        logger.EnqueueText(entry.FormatLogLine());
    }

    /// <summary>把日志行追加到磁盘文件（失败静默，不影响界面）</summary>
    private void AppendLogFile(SocketLogEntry entry)
    {
        try
        {
            var directory = Path.GetDirectoryName(LogFilePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            lock (_fileLock)
            {
                File.AppendAllText(
                    LogFilePath,
                    $"[{entry.TimeText}] {entry.DirectionText} [{entry.Remote}] {entry.Content}{Environment.NewLine}");
            }
        }
        catch
        {
            // 日志落盘失败（目录不可写等）不影响调试功能
        }
    }

    /// <summary>语言热切换后刷新派生文案</summary>
    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(KindDisplay));
        OnPropertyChanged(nameof(TargetDisplay));
        OnPropertyChanged(nameof(StartButtonText));
        OnPropertyChanged(nameof(StopButtonText));
        RefreshStatus();
    }

    #endregion

}
