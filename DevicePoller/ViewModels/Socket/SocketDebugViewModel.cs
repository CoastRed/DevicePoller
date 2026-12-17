using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Socket;
using DevicePoller.Localization;
using DevicePoller.Services;
using DevicePoller.ViewModels.Base;
using DevicePoller.ViewModels.Dialogs;

namespace DevicePoller.ViewModels.Socket;

/// <summary>网络调试页：会话列表与选中会话工作区（会话经新建对话框创建，参数锁定）</summary>
public partial class SocketDebugViewModel : LocalizationAwareViewModelBase
{
    #region 字段与构造

    private readonly ISocketSessionFactory _factory;
    private readonly IDialogService _dialogService;
    private readonly IToastService _toastService;
    private readonly IClipboardService _clipboardService;

    /// <summary>会话列表发生增删等需要持久化的变更时触发（由外壳订阅并自动保存工程）</summary>
    public event EventHandler? ProjectChanged;

    public SocketDebugViewModel(
        ISocketSessionFactory factory,
        PollerProject project,
        IDialogService? dialogService = null,
        IToastService? toastService = null,
        IClipboardService? clipboardService = null)
    {
        _factory = factory;
        _dialogService = dialogService ?? NonInteractiveDialogService.Instance;
        _toastService = toastService ?? NullToastService.Instance;
        _clipboardService = clipboardService ?? NullClipboardService.Instance;
        foreach (var config in project.SocketSessions)
        {
            var session = new SocketSessionViewModel(factory, config, _toastService, _clipboardService, _dialogService);
            session.ProjectChanged += (_, _) => ProjectChanged?.Invoke(this, EventArgs.Empty);
            Sessions.Add(session);
        }

        // 集合为只读属性，增删后手动刷新派生状态（数量摘要与移动端空状态提示）
        Sessions.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(SessionCountText));
            OnPropertyChanged(nameof(HasNoSessions));
        };
    }

    #endregion

    #region 会话列表（可观察属性）

    /// <summary>全部网络调试会话</summary>
    public ObservableCollection<SocketSessionViewModel> Sessions { get; } = [];

    /// <summary>当前选中的会话</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedSession))]
    public partial SocketSessionViewModel? SelectedSession { get; set; }

    /// <summary>是否已选中会话（控制右侧工作区可见性）</summary>
    public bool HasSelectedSession => SelectedSession is not null;

    /// <summary>尚无任何会话（移动端空状态提示用）</summary>
    public bool HasNoSessions => Sessions.Count == 0;

    /// <summary>会话数量摘要</summary>
    public string SessionCountText => LangStrings.Format("Socket_SessionCount", Sessions.Count);

    #endregion

    #region 命令

    /// <summary>弹出新建对话框创建会话（取消则不新增）</summary>
    [RelayCommand]
    private async Task AddSessionAsync()
    {
        var dialogViewModel = new SocketSessionDialogViewModel();
        var result = await _dialogService.ShowSocketSessionDialogAsync(dialogViewModel);
        if (result is null)
        {
            return;
        }

        var name = string.IsNullOrWhiteSpace(result.Name)
            ? LangStrings.Format("Socket_DefaultSessionName", Sessions.Count + 1)
            : result.Name;
        var session = new SocketSessionViewModel(_factory, new SocketSessionConfig
        {
            Name = name,
            Settings = result.Settings,
        }, _toastService, _clipboardService, _dialogService);
        session.ProjectChanged += (_, _) => ProjectChanged?.Invoke(this, EventArgs.Empty);
        Sessions.Add(session);
        SelectedSession = session;
        ProjectChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>确认后删除会话并释放其资源；运行中的会话不可删除</summary>
    [RelayCommand]
    private async Task RemoveSessionAsync(SocketSessionViewModel? session)
    {
        if (session is null || session.IsRunning)
        {
            return;
        }

        if (!await _dialogService.ShowConfirmAsync(
                LangStrings.Get("Socket_RemoveSessionTitle"),
                LangStrings.Format("Socket_RemoveSessionConfirm", session.Name)))
        {
            return;
        }

        var index = Sessions.IndexOf(session);
        _ = session.StopFileLoggingAsync();
        Sessions.Remove(session);
        session.Dispose();
        if (ReferenceEquals(SelectedSession, session))
        {
            SelectedSession = Sessions.Count > 0 ? Sessions[Math.Clamp(index, 0, Sessions.Count - 1)] : null;
        }

        ProjectChanged?.Invoke(this, EventArgs.Empty);
    }

    #endregion

    #region 私有方法

    /// <summary>导出全部会话配置（保存工程时调用）</summary>
    public List<SocketSessionConfig> ExportSocketSessions() =>
        Sessions.Select(session => new SocketSessionConfig
        {
            Name = session.Name,
            Group = session.Group,
            Settings = new Core.Socket.SocketSessionSettings
            {
                Kind = session.Kind,
                Host = session.Host,
                Port = session.Port,
                LocalHost = session.LocalHost,
                LocalPort = session.LocalPort,
                RemoteHost = session.RemoteHost,
                RemotePort = session.RemotePort,
                UseHex = session.UseHex,
                TextEncoding = session.TextEncoding,
                ChecksumMode = session.ChecksumMode,
                TerminatorMode = session.TerminatorMode,
                CustomSuffix = session.CustomSuffix,
            },
            PresetMessages = session.ExportScripts(),
        }).ToList();

    /// <summary>应用退出前安全刷盘关闭全部网络会话的实时落盘文件流</summary>
    public async Task CloseAllFileLoggersAsync()
    {
        foreach (var session in Sessions)
        {
            await session.StopFileLoggingAsync();
        }
    }

    /// <summary>语言热切换后刷新会话派生文案</summary>
    protected override void OnCultureChangedCore()
    {
        foreach (var session in Sessions)
        {
            session.RefreshLocalization();
        }

        OnPropertyChanged(nameof(SessionCountText));
    }

    #endregion

    /// <summary>无对话框服务的兜底实现（测试与无宿主场景）：新建直接取消</summary>
    private sealed class NonInteractiveDialogService : IDialogService
    {
        /// <summary>全局唯一实例</summary>
        public static readonly NonInteractiveDialogService Instance = new();

        /// <summary>不支持连接对话框</summary>
        public Task<ConnectionDialogResult?> ShowConnectionDialogAsync(ConnectionDialogViewModel viewModel)
            => throw new NotSupportedException("此环境不支持连接对话框");

        /// <summary>不支持确认对话框</summary>
        public Task<bool> ShowConfirmAsync(string title, string message)
            => Task.FromResult(false);

        /// <summary>网络会话对话框按取消处理</summary>
        public Task<SocketSessionDialogResult?> ShowSocketSessionDialogAsync(SocketSessionDialogViewModel viewModel)
            => Task.FromResult<SocketSessionDialogResult?>(null);

        /// <summary>保存文件对话框按取消处理</summary>
        public Task<SerialSessionDialogResult?> ShowSerialSessionDialogAsync(SerialSessionDialogViewModel viewModel)
            => Task.FromResult<SerialSessionDialogResult?>(null);

        /// <summary>保存文件对话框按取消处理</summary>
        public Task<string?> PickSaveFilePathAsync(string suggestedFileName)
            => Task.FromResult<string?>(null);

        /// <summary>打开文件对话框按取消处理</summary>
        public Task<string?> PickOpenFilePathAsync(string title, IReadOnlyList<string>? patterns = null)
            => Task.FromResult<string?>(null);

    }
}