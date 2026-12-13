namespace DevicePoller.Core.Socket;

/// <summary>网络调试脚本类型</summary>
public enum SocketScriptType
{
    /// <summary>手动脚本（仅面板内手动发送）</summary>
    Manual,

    /// <summary>定时脚本（连接后自动按间隔发送）</summary>
    Timed,

    /// <summary>自动回复脚本（连接后按规则自动应答）</summary>
    AutoReply,
}

/// <summary>自动回复匹配规则类型</summary>
public enum SocketMatchType
{
    /// <summary>前缀匹配</summary>
    Prefix,

    /// <summary>完整匹配</summary>
    Full,

    /// <summary>包含匹配</summary>
    Contains,
}