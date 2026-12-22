
namespace DevicePoller.ViewModels.Plc;

/// <summary>监控分组运行状态</summary>
public enum MonitorGroupStatus
{
    /// <summary>未启动</summary>
    Stopped,

    /// <summary>连接中</summary>
    Connecting,

    /// <summary>监控中</summary>
    Running,

    /// <summary>启动失败或连接不存在</summary>
    Failed,
}
