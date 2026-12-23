using DevicePoller.Core.Serial;

namespace DevicePoller.Services;

/// <summary>平台壳注入的可选实现：桌面入口提供 Windows 友好名串口枚举与 Velopack 更新，其他端不注入、回退 Core / Services 中的默认实现</summary>
public sealed class PlatformServices(
    Func<ISerialPortEnumerator>? serialPortEnumeratorFactory = null,
    Func<IUpdateService>? updateServiceFactory = null)
{
    public Func<ISerialPortEnumerator>? SerialPortEnumeratorFactory { get; } = serialPortEnumeratorFactory;

    public Func<IUpdateService>? UpdateServiceFactory { get; } = updateServiceFactory;
}