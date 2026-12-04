using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Socket;
using DevicePoller.Localization;

namespace DevicePoller.ViewModels;

/// <summary>网络调试页：会话列表与选中会话工作区</summary>
public partial class SocketDebugViewModel : LocalizationAwareViewModelBase
{
    #region 字段与构造

    private readonly ISocketSessionFactory _factory;

    /// <summary>会话列表发生增删等需要持久化的变更时触发（由外壳订阅并自动保存工程）</summary>
    public event EventHandler? ProjectChanged;

    public SocketDebugViewModel(ISocketSessionFactory factory, PollerProject project)
    {
        _factory = factory;
        foreach (var config in project.SocketSessions)
        {
            Sessions.Add(new SocketSessionViewModel(factory, config));
        }

        if (Sessions.Count == 0)
        {
            // 默认会话为 TCP 客户端，指向本机 8080 端口
            Sessions.Add(new SocketSessionViewModel(
                factory,
                LangStrings.Format("Socket_DefaultSessionName", 1),
                SocketSessionKind.TcpClient));
        }

        SelectedSession = Sessions[0];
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

    /// <summary>会话数量摘要</summary>
    public string SessionCountText => LangStrings.Format("Socket_SessionCount", Sessions.Count);

    #endregion

    #region 命令

    /// <summary>新建 TCP 客户端会话</summary>
    [RelayCommand]
    private void AddSession()
    {
        var session = new SocketSessionViewModel(
            _factory,
            LangStrings.Format("Socket_DefaultSessionName", Sessions.Count + 1),
            SocketSessionKind.TcpClient);
        Sessions.Add(session);
        SelectedSession = session;
        ProjectChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>删除会话（运行中的会话禁止删除）</summary>
    [RelayCommand]
    private void RemoveSession(SocketSessionViewModel? session)
    {
        if (session is null || session.IsRunning)
        {
            return;
        }

        var index = Sessions.IndexOf(session);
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
                SendIntervalMilliseconds = session.SendIntervalMilliseconds,
            },
        }).ToList();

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
}