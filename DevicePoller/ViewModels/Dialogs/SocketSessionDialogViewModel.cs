using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Socket;
using DevicePoller.Localization;
using DevicePoller.ViewModels.Base;

namespace DevicePoller.ViewModels.Dialogs;

/// <summary>新建网络调试会话弹窗结果</summary>
public sealed record SocketSessionDialogResult(string Name, SocketSessionSettings Settings);

/// <summary>新建网络调试会话对话框：按类型（TCP 服务端 / 客户端 / UDP）动态切换参数区，留空自动填默认值</summary>
public sealed partial class SocketSessionDialogViewModel : ViewModelBase
{
    #region 字段与构造

    /// <summary>确认后携带的结果（取消时为 null）</summary>
    public SocketSessionDialogResult? Result { get; private set; }

    /// <summary>校验通过请求关闭（窗口层订阅并携带 Result 关闭）</summary>
    public event EventHandler? ConfirmRequested;

    /// <summary>取消请求关闭</summary>
    public event EventHandler? CancelRequested;

    /// <summary>会话名（可留空，由调用方补默认名）</summary>
    [ObservableProperty]
    public partial string Name { get; set; }

    /// <summary>会话类型（默认 TCP 客户端）</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTcp))]
    [NotifyPropertyChangedFor(nameof(IsUdp))]
    public partial SocketSessionKind Kind { get; set; }

    /// <summary>TCP：主机地址（可留空）</summary>
    [ObservableProperty]
    public partial string Host { get; set; }

    /// <summary>TCP：端口（可留空）</summary>
    [ObservableProperty]
    public partial string Port { get; set; }

    /// <summary>UDP：本地端口（可留空）</summary>
    [ObservableProperty]
    public partial string LocalPort { get; set; }

    /// <summary>UDP：目标地址（可留空）</summary>
    [ObservableProperty]
    public partial string RemoteHost { get; set; }

    /// <summary>UDP：目标端口（可留空）</summary>
    [ObservableProperty]
    public partial string RemotePort { get; set; }

    /// <summary>校验错误信息</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string ErrorMessage { get; set; }

    /// <summary>TCP 端口输入是否触发校验错误</summary>
    [ObservableProperty]
    public partial bool HasPortError { get; set; }

    /// <summary>UDP 本地端口输入是否触发校验错误</summary>
    [ObservableProperty]
    public partial bool HasLocalPortError { get; set; }

    /// <summary>UDP 目标端口输入是否触发校验错误</summary>
    [ObservableProperty]
    public partial bool HasRemotePortError { get; set; }

    public SocketSessionDialogViewModel()
    {
        Name = string.Empty;
        Kind = SocketSessionKind.TcpClient;
        Host = string.Empty;
        Port = string.Empty;
        LocalPort = string.Empty;
        RemoteHost = string.Empty;
        RemotePort = string.Empty;
        ErrorMessage = string.Empty;
    }

    #endregion

    #region 计算属性与选项

    /// <summary>会话类型选项（分段切换数据源）</summary>
    public static IReadOnlyList<SocketSessionKind> KindOptions { get; } =
        [SocketSessionKind.TcpServer, SocketSessionKind.TcpClient, SocketSessionKind.Udp];

    /// <summary>TCP 参数区显隐（服务端与客户端共用 Host/Port）</summary>
    public bool IsTcp => Kind != SocketSessionKind.Udp;

    /// <summary>UDP 参数区显隐</summary>
    public bool IsUdp => Kind == SocketSessionKind.Udp;

    /// <summary>是否存在校验错误提示</summary>
    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    #endregion

    #region 命令

    /// <summary>确认：留空参数填默认值，数字非法则提示</summary>
    [RelayCommand]
    private void Confirm()
    {
        ClearErrors();

        var settings = Kind switch
        {
            SocketSessionKind.TcpServer or SocketSessionKind.TcpClient => BuildTcpSettings(),
            _ => BuildUdpSettings(),
        };
        if (settings is null)
        {
            return;
        }

        Result = new SocketSessionDialogResult(Name.Trim(), settings);
        ConfirmRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>取消</summary>
    [RelayCommand]
    private void Cancel()
        => CancelRequested?.Invoke(this, EventArgs.Empty);

    #endregion

    #region 私有辅助

    /// <summary>组装 TCP 参数（服务端空地址默认 0.0.0.0，客户端默认 127.0.0.1，端口默认 8080）</summary>
    private SocketSessionSettings? BuildTcpSettings()
    {
        var port = ParseOrDefault(Port, 8080);
        if (port is null)
        {
            HasPortError = true;
            ErrorMessage = LangStrings.Get("Socket_DialogInvalidNumber");
            return null;
        }

        var host = string.IsNullOrWhiteSpace(Host)
            ? (Kind == SocketSessionKind.TcpServer ? "0.0.0.0" : "127.0.0.1")
            : Host.Trim();
        return new SocketSessionSettings { Kind = Kind, Host = host, Port = port.Value };
    }

    /// <summary>组装 UDP 参数（本地与目标端口默认 8080，目标地址默认 127.0.0.1）</summary>
    private SocketSessionSettings? BuildUdpSettings()
    {
        var localPort = ParseOrDefault(LocalPort, 8080);
        var remotePort = ParseOrDefault(RemotePort, 8080);
        if (localPort is null || remotePort is null)
        {
            HasLocalPortError = localPort is null;
            HasRemotePortError = remotePort is null;
            ErrorMessage = LangStrings.Get("Socket_DialogInvalidNumber");
            return null;
        }

        return new SocketSessionSettings
        {
            Kind = SocketSessionKind.Udp,
            LocalHost = "127.0.0.1",
            LocalPort = localPort.Value,
            RemoteHost = string.IsNullOrWhiteSpace(RemoteHost) ? "127.0.0.1" : RemoteHost.Trim(),
            RemotePort = remotePort.Value,
        };
    }

    /// <summary>解析可空整数（空白返回默认值，非法返回 null）</summary>
    private static int? ParseOrDefault(string text, int defaultValue)
        => string.IsNullOrWhiteSpace(text) ? defaultValue : int.TryParse(text.Trim(), out var value) ? value : null;

    private void ClearErrors()
    {
        ErrorMessage = string.Empty;
        HasPortError = false;
        HasLocalPortError = false;
        HasRemotePortError = false;
    }

    partial void OnKindChanged(SocketSessionKind value) => ClearErrors();

    partial void OnPortChanged(string value) => HasPortError = false;

    partial void OnLocalPortChanged(string value) => HasLocalPortError = false;

    partial void OnRemotePortChanged(string value) => HasRemotePortError = false;

    #endregion
}