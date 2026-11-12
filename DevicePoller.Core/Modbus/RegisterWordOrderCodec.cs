using System;

namespace DevicePoller.Core.Modbus;

/// <summary>
/// 寄存器排列方式编解码：在协议客户端实现层应用字/字节排列
/// 上层（读写面板、轮询）无需感知排列方式，按标准大端（ABCD）解释寄存器数据即可
/// </summary>
public static class RegisterWordOrderCodec
{
    /// <summary>
    /// 按排列方式重排寄存器数组（按 blockRegisters 个寄存器一块处理）
    /// ABCD 原序；BADC 每个寄存器内字节互换；CDAB 块内相邻寄存器互换；DCBA 块内寄存器反序
    /// </summary>
    public static ushort[] Apply(RegisterWordOrder order, ReadOnlySpan<ushort> regs, int blockRegisters)
    {
        var result = regs.ToArray();
        if (order == RegisterWordOrder.ABCD || blockRegisters <= 1)
        {
            return result;
        }

        var blockCount = result.Length / blockRegisters;
        for (var b = 0; b < blockCount; b++)
        {
            var offset = b * blockRegisters;
            switch (order)
            {
                case RegisterWordOrder.BADC:
                    for (var i = 0; i < blockRegisters; i++)
                    {
                        result[offset + i] = (ushort)((result[offset + i] << 8) | (result[offset + i] >> 8));
                    }

                    break;
                case RegisterWordOrder.CDAB:
                    // 块内相邻寄存器两两互换
                    for (var i = 0; i + 1 < blockRegisters; i += 2)
                    {
                        (result[offset + i], result[offset + i + 1]) = (result[offset + i + 1], result[offset + i]);
                    }

                    break;
                case RegisterWordOrder.DCBA:
                    // 全反转 = 寄存器反序 + 每个寄存器内字节互换
                    result.AsSpan(offset, blockRegisters).Reverse();
                    for (var i = 0; i < blockRegisters; i++)
                    {
                        result[offset + i] = (ushort)((result[offset + i] << 8) | (result[offset + i] >> 8));
                    }

                    break;
            }
        }

        return result;
    }
}