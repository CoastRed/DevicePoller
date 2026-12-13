using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Serial;
using DevicePoller.Localization;
using DevicePoller.Services;
using DevicePoller.ViewModels.Base;
using DevicePoller.ViewModels.Dialogs;

namespace DevicePoller.ViewModels.Serial;

/// <summary>串口调试页：会话列表与选中会话工作区（会话经新建弹窗创建，连接核心参数锁定）</summary>
public partial class SerialDebugViewModel : LocalizationAwareViewModelBase
{
    #region 字段与构造

    private readonly ISerialSessionFactory _factory;
    private readonly ISerialPortEnumerator _portEnumerator;
    private readonly IDialogService _dialogService;
    private readonly IToastService _toastService;
    private readonly IClipboardService _clipboardService;
    private readonly Action<Action>? _dispatchToUi;

    /// <summary>会话列表或配置变更需要持久化时触发</summary>
    public event EventHandler? ProjectChanged;

    public SerialDebugViewModel(
        ISerialSessionFactory factory,
        ISerialPortEnumerator portEnumerator,
        PollerProject project,
        IDialogService? dialogService = null,
        IToastService? toastService = null,
        IClipboardService? clipboardService = null,
        Action<Action>? dispatchToUi = null)
    {
        _factory = factory;
        _portEnumerator = portEnumerator;
        _dialogService = dialogService ?? NonInteractiveSerialDialogService.Instance;
        _toastService = toastService ?? NullToastService.Instance;
        _clipboardService = clipboardService ?? NullClipboardService.Instance;
        _dispatchToUi = dispatchToUi;

        foreach (var config in project.SerialSessions)
        {
            var session = CreateSessionViewModel(config);
            Sessions.Add(session);
        }

        if (Sessions.Count > 0)
        {
            SelectedSession = Sessions[0];
        }
    }

    #endregion

    #region 会话列表（可观察属性）

    /// <summary>全部串口调试会话</summary>
    public ObservableCollection<SerialSessionViewModel> Sessions { get; } = [];

    /// <summary>当前选中的串口会话</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedSession))]
    public partial SerialSessionViewModel? SelectedSession { get; set; }

    /// <summary>是否已选中会话</summary>
    public bool HasSelectedSession => SelectedSession is not null;

    /// <summary>会话数量摘要</summary>
    public string SessionCountText => LangStrings.Format("Serial_SessionCount", Sessions.Count);

    #endregion

    #region 命令

    /// <summary>弹出新建串口会话对话框创建会话</summary>
    [RelayCommand]
    private async Task AddSessionAsync()
    {
        var dialogViewModel = new SerialSessionDialogViewModel(_portEnumerator);
        await CreateSessionFromDialogAsync(dialogViewModel);
    }

    /// <summary>以已有会话为模板复制参数和脚本新建会话</summary>
    [RelayCommand]
    private async Task DuplicateSessionAsync(SerialSessionViewModel? source)
    {
        if (source is null)
        {
            return;
        }

        var dialogViewModel = new SerialSessionDialogViewModel(_portEnumerator, source.ToConfig());
        await CreateSessionFromDialogAsync(dialogViewModel);
    }

    /// <summary>删除串口会话（打开中或重连中的会话禁止删除，删除前二次确认）</summary>
    [RelayCommand]
    private async Task RemoveSessionAsync(SerialSessionViewModel? session)
    {
        if (session is null || session.IsActive)
        {
            return;
        }

        var confirmed = await _dialogService.ShowConfirmAsync(
            LangStrings.Get("Serial_DeleteTitle"),
            LangStrings.Format("Serial_DeleteConfirm", session.Name));
        if (!confirmed)
        {
            return;
        }

        var wasSelected = ReferenceEquals(SelectedSession, session);
        await session.DisposeAsync();
        Sessions.Remove(session);
        if (wasSelected)
        {
            SelectedSession = Sessions.FirstOrDefault();
        }

        OnPropertyChanged(nameof(SessionCountText));
        ProjectChanged?.Invoke(this, EventArgs.Empty);
    }

    #endregion

    #region 工程持久化与生命周期

    /// <summary>导出当前全部串口会话配置以写入工程文件</summary>
    public List<SerialSessionConfig> ExportSerialSessions()
        => Sessions.Select(static s => s.ToConfig()).ToList();

    /// <summary>应用退出前安全关闭并释放全部打开的串口会话与落盘流</summary>
    public async Task CloseAllSessionsAsync()
    {
        foreach (var session in Sessions)
        {
            await session.DisposeAsync();
        }
    }

    /// <inheritdoc />
    protected override void OnCultureChangedCore()
    {
        foreach (var session in Sessions)
        {
            session.RefreshLocalization();
        }

        OnPropertyChanged(nameof(SessionCountText));
    }

    #endregion

    #region 私有辅助

    private async Task CreateSessionFromDialogAsync(SerialSessionDialogViewModel dialogViewModel)
    {
        var result = await _dialogService.ShowSerialSessionDialogAsync(dialogViewModel);
        if (result is null)
        {
            return;
        }

        var name = string.IsNullOrWhiteSpace(result.Name)
            ? LangStrings.Format("Serial_DefaultSessionName", Sessions.Count + 1)
            : result.Name;
        var config = new SerialSessionConfig
        {
            Name = name,
            Group = result.Group,
            Settings = result.Settings,
            PresetMessages = result.PresetMessages.ToList(),
        };
        var session = CreateSessionViewModel(config);
        Sessions.Add(session);
        SelectedSession = session;
        OnPropertyChanged(nameof(SessionCountText));
        ProjectChanged?.Invoke(this, EventArgs.Empty);
    }

    private SerialSessionViewModel CreateSessionViewModel(SerialSessionConfig config)
    {
        var session = new SerialSessionViewModel(
            _factory,
            config,
            _toastService,
            _clipboardService,
            _dialogService,
            _dispatchToUi);
        session.ProjectChanged += (_, _) => ProjectChanged?.Invoke(this, EventArgs.Empty);
        return session;
    }

    private sealed class NonInteractiveSerialDialogService : IDialogService
    {
        public static readonly NonInteractiveSerialDialogService Instance = new();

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