
namespace DevicePoller.ViewModels.Serial;

/// <summary>串口会话生命周期状态</summary>
public enum SerialSessionState
{
    /// <summary>未打开</summary>
    Closed,

    /// <summary>正在打开</summary>
    Opening,

    /// <summary>已打开运行中</summary>
    Open,

    /// <summary>异常断开后自动重连中</summary>
    Reconnecting,

    /// <summary>打开失败或异常断开</summary>
    Faulted,
}
