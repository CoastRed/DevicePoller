
namespace DevicePoller.ViewModels.Socket;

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
