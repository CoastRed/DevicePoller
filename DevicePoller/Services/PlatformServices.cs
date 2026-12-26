using DevicePoller.Core.Serial;

namespace DevicePoller.Services;

/// <summary>平台壳注入的可选实现：桌面入口提供 Windows 友好名串口枚举与 Velopack 更新，Android 提供结束进程；未注入项回退 Core / Services 中的默认实现</summary>
public sealed class PlatformServices(
    Func<ISerialPortEnumerator>? serialPortEnumeratorFactory = null,
    Func<IUpdateService>? updateServiceFactory = null,
    Action? exitProcess = null)
{
    /// <summary>单视图平台结束进程（导入工程后需重新加载）；桌面经窗口生命周期退出，无需注入</summary>
    public Action? ExitProcess { get; } = exitProcess;

    public Func<ISerialPortEnumerator>? SerialPortEnumeratorFactory { get; } = serialPortEnumeratorFactory;

    public Func<IUpdateService>? UpdateServiceFactory { get; } = updateServiceFactory;
}