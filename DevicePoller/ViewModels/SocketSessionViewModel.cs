using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Socket;
using DevicePoller.Localization;
using Avalonia.Media;

namespace DevicePoller.ViewModels;

/// <summary>网络调试日志条目（不可变展示数据）</summary>
public sealed class SocketLogEntry
{
    /// <summary>创建日志条目</summary>
    public SocketLogEntry(DateTimeOffset time, bool isIncoming, string remote, string content)
    {
        Time = time;
        IsIncoming = isIncoming;
        Remote = remote;
        Content = content;
    }

    /// <summary>记录时间</summary>
    public DateTimeOffset Time { get; }

    /// <summary>时间文本（时分秒毫秒）</summary>
    public string TimeText => Time.ToString("HH:mm:ss.fff");

    /// <summary>是否接收方向（false 为发送）</summary>
    public bool IsIncoming { get; }

    /// <summary>方向符号（接收显示 ←，发送显示 →）</summary>
    public string DirectionText => IsIncoming ? "←" : "→";

    /// <summary>对端地址</summary>
    public string Remote { get; }

    /// <summary>内容文本（按会话编码显示）</summary>
    public string Content { get; }
}

/// <summary>TCP 服务端已连接客户端条目</summary>
public sealed class SocketClientItem
{
    /// <summary>创建客户端条目</summary>
    public SocketClientItem(string id, string display)
    {
        Id = id;
        Display = display;
    }

    /// <summary>客户端标识（定向发送用）</summary>
    public string Id { get; }

    /// <summary>显示文本（远端地址）</summary>
    public string Display { get; }
}

/// <summary>单个网络调试会话：参数编辑、启停、收发与日志</summary>
public partial class SocketSessionViewModel : LocalizationAwareViewModelBase
{
    #region 字段与构造

    /// <summary>接收区最多保留的日志条数</summary>
    private const int MaxLogCount = 1000;

    /// <summary>收发日志落盘目录（复用应用日志目录）</summary>
    private const string LogFilePath = "logs/SocketDebug.log";

    private readonly ISocketSessionFactory _factory;
    private readonly object _fileLock = new();
    private ISocketSession? _session;
    private CancellationTokenSource? _sendLoopCts;
    private Task? _sendLoopTask;
    private string _stateMessage = string.Empty;

    /// <summary>创建空白会话</summary>
    public SocketSessionViewModel(ISocketSessionFactory factory, string name, SocketSessionKind kind)
    {
        _factory = factory;
        Name = name;
        Kind = kind;
        RefreshStatus();
    }

    /// <summary>从工程配置恢复会话</summary>
    public SocketSessionViewModel(ISocketSessionFactory factory, Core.Configuration.SocketSessionConfig config)
    {
        _factory = factory;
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
        SendIntervalMilliseconds = config.Settings.SendIntervalMilliseconds;
        RefreshStatus();
    }

    #endregion

    #region 可观察属性

    /// <summary>会话显示名</summary>
    [ObservableProperty]
    public partial string Name { get; set; }

    /// <summary>所属分组名（空表示未分组）</summary>
    [ObservableProperty]
    public partial string Group { get; set; }

    /// <summary>会话类型（运行中禁止切换）</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(KindDisplay))]
    [NotifyPropertyChangedFor(nameof(TargetDisplay))]
    [NotifyPropertyChangedFor(nameof(IsServerKind))]
    [NotifyPropertyChangedFor(nameof(IsClientKind))]
    public partial SocketSessionKind Kind { get; set; }

    /// <summary>TCP：主机地址（服务端为监听地址，客户端为远端地址）</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TargetDisplay))]
    public partial string Host { get; set; }

    /// <summary>TCP：端口（服务端为监听端口，客户端为远端端口）</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TargetDisplay))]
    public partial int Port { get; set; }

    /// <summary>UDP：本机绑定主机地址</summary>
    [ObservableProperty]
    public partial string LocalHost { get; set; }

    /// <summary>UDP：本机绑定端口</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TargetDisplay))]
    public partial int LocalPort { get; set; }

    /// <summary>UDP：发送目标主机地址</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TargetDisplay))]
    public partial string RemoteHost { get; set; }

    /// <summary>UDP：发送目标端口</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TargetDisplay))]
    public partial int RemotePort { get; set; }

    /// <summary>收发内容按十六进制解析与显示</summary>
    [ObservableProperty]
    public partial bool UseHex { get; set; }

    /// <summary>定时发送周期（毫秒），0 表示不启用</summary>
    [ObservableProperty]
    public partial int SendIntervalMilliseconds { get; set; }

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

    /// <summary>会话类型选项（下拉框数据源）</summary>
    public static IReadOnlyList<SocketSessionKind> KindOptions { get; } =
        [SocketSessionKind.TcpServer, SocketSessionKind.TcpClient, SocketSessionKind.Udp];

    /// <summary>接收日志条目列表</summary>
    public ObservableCollection<SocketLogEntry> LogEntries { get; } = [];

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

    /// <summary>是否为 TCP 服务端（显示客户端下拉）</summary>
    public bool IsServerKind => Kind == SocketSessionKind.TcpServer;

    /// <summary>是否为 TCP 客户端（地址端口即远端）</summary>
    public bool IsClientKind => Kind == SocketSessionKind.TcpClient;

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
            _stateMessage = ex.Message;
            RefreshStatus();
            return;
        }

        _session = session;
        IsRunning = true;
        _stateMessage = BuildTargetText();
        RefreshStatus();
        StartSendLoop();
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

        StopSendLoop();
        _session = null;
        IsRunning = false;
        Clients.Clear();
        SelectedClient = null;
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

    #endregion

    #region 私有方法

    /// <summary>按当前编辑内容组装会话参数</summary>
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
        SendIntervalMilliseconds = SendIntervalMilliseconds,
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

        StatusText = LangStrings.Format(
            Kind switch
            {
                SocketSessionKind.TcpServer => "Socket_FormatListening",
                SocketSessionKind.TcpClient => "Socket_FormatConnected",
                _ => "Socket_FormatBound",
            },
            _stateMessage.Length > 0 ? _stateMessage : BuildTargetText());
    }

    /// <summary>发送当前发送区内容（手动与定时共用）</summary>
    private async Task SendCurrentAsync()
    {
        var session = _session;
        if (session is null)
        {
            AddSystemLog(LangStrings.Get("Socket_LogNotStarted"));
            return;
        }

        if (!SocketDataEncoder.TryParse(InputText, UseHex, out var data))
        {
            AddSystemLog(LangStrings.Get("Socket_LogHexInvalid"));
            return;
        }

        if (data.Length == 0)
        {
            return;
        }

        try
        {
            await session.SendAsync(data, SelectedClient?.Id);
        }
        catch (Exception ex)
        {
            AddSystemLog(ex.Message);
            return;
        }

        AddLog(true, SelectedClient?.Display ?? BuildTargetText(), SocketDataEncoder.ToDisplayText(data, UseHex));
    }

    /// <summary>启动定时发送循环（周期大于 0 时）</summary>
    private void StartSendLoop()
    {
        if (SendIntervalMilliseconds <= 0)
        {
            return;
        }

        _sendLoopCts = new CancellationTokenSource();
        var token = _sendLoopCts.Token;
        _sendLoopTask = Task.Run(async () =>
        {
            try
            {
                using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(SendIntervalMilliseconds));
                while (await timer.WaitForNextTickAsync(token))
                {
                    await SendCurrentAsync();
                }
            }
            catch (OperationCanceledException)
            {
                // 定时发送被停止，属正常流程
            }
        });
    }

    /// <summary>停止定时发送循环</summary>
    private void StopSendLoop()
    {
        if (_sendLoopCts is null)
        {
            return;
        }

        _sendLoopCts.Cancel();
        _sendLoopCts.Dispose();
        _sendLoopCts = null;
        _sendLoopTask = null;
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

                Clients.Remove(client);
            }
        }

        if (e.IsConnected && !IsServerKind)
        {
            _stateMessage = e.Message;
            RefreshStatus();
        }

        AddLog(false, e.Message, LangStrings.Get(e.IsConnected ? "Socket_LogConnected" : "Socket_LogDisconnected"));
    }

    /// <summary>追加一条收发日志（含落盘）</summary>
    private void AddLog(bool isOutgoing, string remote, string content)
    {
        var entry = new SocketLogEntry(DateTimeOffset.Now, !isOutgoing, remote, content);
        LogEntries.Add(entry);
        while (LogEntries.Count > MaxLogCount)
        {
            LogEntries.RemoveAt(0);
        }

        AppendLogFile(entry);
    }

    /// <summary>追加一条系统提示日志（无方向符号）</summary>
    private void AddSystemLog(string message)
    {
        AddLog(false, string.Empty, message);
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
        RefreshStatus();
    }

    #endregion

    #region 生命周期

    /// <summary>释放资源（停止定时循环）</summary>
    protected override void DisposeCore()
    {
        StopSendLoop();
    }

    #endregion
}