using DevicePoller.Core.Modbus;

namespace DevicePoller.Core.Abstractions;

/// <summary>按连接参数创建协议客户端，调用方负责生命周期（Dispose）</summary>
public interface IProtocolClientFactory
{
    /// <summary>创建未连接的客户端实例</summary>
    IProtocolClient Create(ModbusConnectionSettings settings);
}
