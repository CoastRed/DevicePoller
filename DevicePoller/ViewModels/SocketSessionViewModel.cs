using System.Collections.ObjectModel;
using System.Collections.Specialized;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Socket;
using DevicePoller.Localization;
using DevicePoller.Services;
using Avalonia.Media;

namespace DevicePoller.ViewModels;

/// <summary>网络调试日志条目（不可变展示数据）</summary>
public sealed class SocketLogEntry
{
    /// <summary>创建日志条目（isSystem 表示非收发的提示信息）</summary>
    public SocketLogEntry(DateTimeOffset time, bool isIncoming, string remote, string content, bool isSystem = false, bool useHex = false)
    {
        Time = time;
        IsIncoming = isIncoming;
        Remote = remote;
        Content = content;
        IsSystem = isSystem;
        UseHex = useHex;
    }

    /// <summary>记录时间</summary>
    public DateTimeOffset Time { get; }

    /// <summary>时间文本（年月日时分秒毫秒）</summary>
    public string TimeText => Time.ToString("yyyy-MM-dd HH:mm:ss.fff");

    /// <summary>是否接收方向（false 为发送）</summary>
    public bool IsIncoming { get; }

    /// <summary>是否为系统提示条目（连接失败、格式错误等）</summary>
    public bool IsSystem { get; }

    /// <summary>内容是否按十六进制展示（系统消息无模式）</summary>
    public bool UseHex { get; }

    /// <summary>方向标签文字（随创建时语言，历史条目不刷新）</summary>
    public string DirectionLabel => IsSystem
        ? string.Empty
        : LangStrings.Get(IsIncoming ? "Socket_TagIncoming" : "Socket_TagOutgoing");

    /// <summary>方向符号（接收显示 ←，发送显示 →）</summary>
    public string DirectionText => IsIncoming ? "←" : "→";

    /// <summary>内容模式标签（十六进制/文本，系统消息为空）</summary>
    public string ModeLabel => IsSystem
        ? string.Empty
        : LangStrings.Get(UseHex ? "Socket_TagHex" : "Socket_TagText");

    /// <summary>是否显示内容模式标签（系统消息无模式）</summary>
    public bool HasMode => !IsSystem;

    /// <summary>对端地址</summary>
    public string Remote { get; }

    /// <summary>内容文本（按会话编码显示）</summary>
    public string Content { get; }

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

/// <summary>
/// 单个网络调试会话：启停、收发与日志
/// 连接参数（类型、地址、端口）在创建时确定且不可更改，仅发送行为参数（十六进制）可调
/// </summary>
public partial class SocketSessionViewModel : LocalizationAwareViewModelBase
{
    #region 字段与构造

    /// <summary>接收区最多保留的日志条数</summary>
    private const int MaxLogCount = 1000;

    /// <summary>收发日志落盘文件（复用应用日志目录）</summary>
    private const string LogFilePath = "logs/SocketDebug.log";

    private readonly ISocketSessionFactory _factory;
    private readonly IToastService _toastService;
    private readonly IClipboardService _clipboardService;
    private readonly object _fileLock = new();
    private ISocketSession? _session;

    /// <summary>从工程配置恢复会话</summary>
    public SocketSessionViewModel(
        ISocketSessionFactory factory,
        SocketSessionConfig config,
        IToastService? toastService = null,
        IClipboardService? clipboardService = null)
    {
        _factory = factory;
        _toastService = toastService ?? NullToastService.Instance;
        _clipboardService = clipboardService ?? NullClipboardService.Instance;
        LogEntries.CollectionChanged += OnLogEntriesCollectionChanged;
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


    /// <summary>发送区内容文本</summary>
    [ObservableProperty]
    public partial string InputText { get; set; }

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

    /// <summary>是否有搜索关键字（控制清除按钮显示）</summary>
    public bool HasSearchText => !string.IsNullOrEmpty(SearchText);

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
        SocketSessionKind.Udp => $"{LocalHost}:{LocalPort}",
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

        if (!SocketDataEncoder.TryParse(InputText, UseHex, out var data))
        {
            _toastService.ShowError(LangStrings.Get("Socket_LogHexInvalid"));
            return;
        }

        if (data.Length == 0)
        {
            return;
        }

        if (!SendSuffixBuilder.TryBuild(data, ChecksumMode, TerminatorMode, CustomSuffix, UseHex, out var sendData, out var suffixErrorKey))
        {
            _toastService.ShowError(LangStrings.Get(suffixErrorKey));
            return;
        }

        try
        {
            // 全部客户端选项映射为 null 广播
            var targetId = SelectedClient is { IsAllClients: false } client ? client.Id : null;
            await session.SendAsync(sendData, targetId);
        }
        catch (Exception ex)
        {
            _toastService.ShowError(ex.Message);
            return;
        }

        AddLog(true, SelectedClient?.Display ?? BuildTargetText(), SocketDataEncoder.ToDisplayText(sendData, UseHex));
        if (ClearInputAfterSend)
        {
            InputText = string.Empty;
        }
    }

    /// <summary>底层接收数据回调（IO 线程，调度回 UI 线程展示）</summary>
    private void OnSessionDataReceived(object? sender, SocketDataReceivedEventArgs e)
    {
        var content = SocketDataEncoder.ToDisplayText(e.Data, UseHex);
        Dispatcher.UIThread.Post(() => AddLog(false, e.RemoteEndPoint, content));
    }

    /// <summary>底层状态变化回调（IO 线程，调度回 UI 线程处理）</summary>
    private void OnSessionStateChanged(object? sender, SocketStateChangedEventArgs e)
    {
        Dispatcher.UIThread.Post(() => HandleStateChanged(e));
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
    private void AddLog(bool isOutgoing, string remote, string content)
    {
        var entry = new SocketLogEntry(DateTimeOffset.Now, !isOutgoing, remote, content, useHex: UseHex);
        LogEntries.Add(entry);
        while (LogEntries.Count > MaxLogCount)
        {
            LogEntries.RemoveAt(0);
        }

        AppendLogFile(entry);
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
    partial void OnCustomSuffixChanged(string value) => OnPropertyChanged(nameof(HasCustomSuffix));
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