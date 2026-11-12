namespace DevicePoller.Core.Modbus;

/// <summary>
/// 寄存器与基础类型互转：按大端（ABCD）组合/拆分
/// 供类型化读写扩展与 UI 解码共用，排列方式已在协议客户端实现层重排，此处只处理标准大端
/// </summary>
public static class ModbusValueCodec
{
    #region 标量解码

    public static short ToInt16(ReadOnlySpan<ushort> regs) => (short)regs[0];

    public static ushort ToUInt16(ReadOnlySpan<ushort> regs) => regs[0];

    public static int ToInt32(ReadOnlySpan<ushort> regs)
        => (int)((uint)regs[0] << 16 | regs[1]);

    public static uint ToUInt32(ReadOnlySpan<ushort> regs)
        => (uint)regs[0] << 16 | regs[1];

    public static long ToInt64(ReadOnlySpan<ushort> regs)
        => (long)ToUInt64(regs);

    public static ulong ToUInt64(ReadOnlySpan<ushort> regs)
        => (ulong)regs[0] << 48 | (ulong)regs[1] << 32 | (ulong)regs[2] << 16 | regs[3];

    public static float ToFloat32(ReadOnlySpan<ushort> regs)
        => BitConverter.UInt32BitsToSingle(ToUInt32(regs));

    public static double ToFloat64(ReadOnlySpan<ushort> regs)
        => BitConverter.UInt64BitsToDouble(ToUInt64(regs));

    #endregion

    #region 数组解码（寄存器总数必须是单值占用寄存器数的整数倍）

    public static short[] ToInt16s(ReadOnlySpan<ushort> regs)
    {
        var result = new short[regs.Length];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = (short)regs[i];
        }

        return result;
    }

    public static ushort[] ToUInt16s(ReadOnlySpan<ushort> regs) => regs.ToArray();

    public static int[] ToInt32s(ReadOnlySpan<ushort> regs)
    {
        var result = new int[regs.Length / 2];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = ToInt32(regs.Slice(i * 2, 2));
        }

        return result;
    }

    public static uint[] ToUInt32s(ReadOnlySpan<ushort> regs)
    {
        var result = new uint[regs.Length / 2];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = ToUInt32(regs.Slice(i * 2, 2));
        }

        return result;
    }

    public static long[] ToInt64s(ReadOnlySpan<ushort> regs)
    {
        var result = new long[regs.Length / 4];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = ToInt64(regs.Slice(i * 4, 4));
        }

        return result;
    }

    public static ulong[] ToUInt64s(ReadOnlySpan<ushort> regs)
    {
        var result = new ulong[regs.Length / 4];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = ToUInt64(regs.Slice(i * 4, 4));
        }

        return result;
    }

    public static float[] ToFloat32s(ReadOnlySpan<ushort> regs)
    {
        var result = new float[regs.Length / 2];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = ToFloat32(regs.Slice(i * 2, 2));
        }

        return result;
    }

    public static double[] ToFloat64s(ReadOnlySpan<ushort> regs)
    {
        var result = new double[regs.Length / 4];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = ToFloat64(regs.Slice(i * 4, 4));
        }

        return result;
    }

    #endregion

    #region 标量编码

    public static ushort[] FromInt16(short value) => [(ushort)value];

    public static ushort[] FromUInt16(ushort value) => [value];

    public static ushort[] FromInt32(int value) => [(ushort)((uint)value >> 16), (ushort)value];

    public static ushort[] FromUInt32(uint value) => [(ushort)(value >> 16), (ushort)value];

    public static ushort[] FromInt64(long value)
    {
        var bits = (ulong)value;
        return [(ushort)(bits >> 48), (ushort)(bits >> 32), (ushort)(bits >> 16), (ushort)bits];
    }

    public static ushort[] FromUInt64(ulong value)
        => [(ushort)(value >> 48), (ushort)(value >> 32), (ushort)(value >> 16), (ushort)value];

    public static ushort[] FromFloat32(float value)
    {
        var bits = BitConverter.SingleToUInt32Bits(value);
        return [(ushort)(bits >> 16), (ushort)bits];
    }

    public static ushort[] FromFloat64(double value)
    {
        var bits = BitConverter.DoubleToUInt64Bits(value);
        return [(ushort)(bits >> 48), (ushort)(bits >> 32), (ushort)(bits >> 16), (ushort)bits];
    }

    #endregion
}
