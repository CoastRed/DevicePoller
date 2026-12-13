namespace DevicePoller.Core.Serial;

/// <summary>串口硬件状态引脚电平快照</summary>
public readonly record struct SerialPinState(bool CtsHolding, bool DsrHolding, bool CdHolding, bool IsSupported)
{
    /// <summary>未知或平台不支持引脚读取时的默认快照</summary>
    public static SerialPinState Unsupported => new(false, false, false, false);
}