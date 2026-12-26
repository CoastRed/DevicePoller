namespace DevicePoller.Core.Modbus;

/// <summary>可在运行中调整读写超时的传输；共享通道按当前使用者的连接配置设置</summary>
public interface ITimeoutAdjustable
{
    int TimeoutMilliseconds { set; }
}
