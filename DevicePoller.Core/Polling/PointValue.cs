namespace DevicePoller.Core.Polling;

/// <summary>单点位的读取结果：位区看 Bit；寄存器区为已按连接字序还原的寄存器</summary>
public sealed record PointValue(bool Bit, ushort[] Registers);
