using DevicePoller.Core.Modbus;

namespace DevicePoller.Core.Abstractions;

/// <summary>按连接参数创建协议客户端，调用方负责生命周期（Dispose）</summary>
public interface IProtocolClientFactory
{
    /// <summary>创建未连接的客户端实例；connectionName 仅用于日志标识，可为空</summary>
    IProtocolClient Create(ModbusConnectionSettings settings, string? connectionName = null);

    /// <summary>创建扫描用的探测客户端：不自动重试、不记通讯日志；默认实现退回普通客户端</summary>
    IProtocolClient CreateProbe(ModbusConnectionSettings settings, string? connectionName = null)
        => Create(settings, connectionName);
}
