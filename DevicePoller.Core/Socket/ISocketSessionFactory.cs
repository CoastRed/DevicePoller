namespace DevicePoller.Core.Socket;

/// <summary>网络调试会话工厂</summary>
public interface ISocketSessionFactory
{
    /// <summary>按类型与参数创建会话实例</summary>
    ISocketSession Create(SocketSessionKind kind, SocketSessionSettings settings);
}