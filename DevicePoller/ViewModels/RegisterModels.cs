using DevicePoller.Core.Modbus;
using System.Globalization;

namespace DevicePoller.ViewModels;

/// <summary>结果表格行</summary>
public sealed record RegisterRow(int Address, string Value, string Hex);

/// <summary>轮询监视行（含区类型列）</summary>
public sealed record MonitorRow(string Area, int Address, string Value, string Hex);

/// <summary>读写面板共享解析与行构造</summary>
internal static class RegisterPanelParse
{
    /// <summary>解析从站号/地址/数量（失败时输出默认值并返回 false）</summary>
    public static bool TryParseCommon(string slaveIdText, string startText, string countText, out byte slaveId, out ushort start, out ushort count)
    {
        slaveId = 0;
        start = 0;
        count = 0;
        if (!byte.TryParse(slaveIdText, out slaveId)
            || !ushort.TryParse(startText, out start)
            || !ushort.TryParse(countText, out count)
            || count == 0)
        {
            return false;
        }

        return true;
    }

    /// <summary>解析逗号分隔的写值（按数据类型解析为对应类型数组）</summary>
    public static bool TryParseValues(string text, RegisterDataType dataType, out Array values)
    {
        values = Array.Empty<ushort>();
        var parts = text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            return false;
        }

        switch (dataType)
        {
            case RegisterDataType.Int16:
                {
                    var result = new short[parts.Length];
                    for (var i = 0; i < parts.Length; i++)
                    {
                        if (!short.TryParse(parts[i], out result[i]))
                        {
                            return false;
                        }
                    }

                    values = result;
                    return true;
                }

            case RegisterDataType.UInt16:
                {
                    var result = new ushort[parts.Length];
                    for (var i = 0; i < parts.Length; i++)
                    {
                        if (!ushort.TryParse(parts[i], out result[i]))
                        {
                            return false;
                        }
                    }

                    values = result;
                    return true;
                }

            case RegisterDataType.Int32:
                {
                    var result = new int[parts.Length];
                    for (var i = 0; i < parts.Length; i++)
                    {
                        if (!int.TryParse(parts[i], out result[i]))
                        {
                            return false;
                        }
                    }

                    values = result;
                    return true;
                }

            case RegisterDataType.UInt32:
                {
                    var result = new uint[parts.Length];
                    for (var i = 0; i < parts.Length; i++)
                    {
                        if (!uint.TryParse(parts[i], out result[i]))
                        {
                            return false;
                        }
                    }

                    values = result;
                    return true;
                }

            case RegisterDataType.Int64:
                {
                    var result = new long[parts.Length];
                    for (var i = 0; i < parts.Length; i++)
                    {
                        if (!long.TryParse(parts[i], out result[i]))
                        {
                            return false;
                        }
                    }

                    values = result;
                    return true;
                }

            case RegisterDataType.UInt64:
                {
                    var result = new ulong[parts.Length];
                    for (var i = 0; i < parts.Length; i++)
                    {
                        if (!ulong.TryParse(parts[i], out result[i]))
                        {
                            return false;
                        }
                    }

                    values = result;
                    return true;
                }

            case RegisterDataType.Float32:
                {
                    var result = new float[parts.Length];
                    for (var i = 0; i < parts.Length; i++)
                    {
                        if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out result[i]))
                        {
                            return false;
                        }
                    }

                    values = result;
                    return true;
                }

            case RegisterDataType.Float64:
                {
                    var result = new double[parts.Length];
                    for (var i = 0; i < parts.Length; i++)
                    {
                        if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out result[i]))
                        {
                            return false;
                        }
                    }

                    values = result;
                    return true;
                }

            default:
                return false;
        }
    }

    /// <summary>解析逗号分隔的写值（线圈用原始 16 位值）</summary>
    public static bool TryParseValues(string text, out ushort[] values)
    {
        values = Array.Empty<ushort>();
        var parts = text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            return false;
        }

        values = new ushort[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!ushort.TryParse(parts[i], out values[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>线圈布尔数组 → 行集合</summary>
    public static RegisterRow[] ToRows(ushort start, ReadOnlySpan<bool> values)
    {
        var rows = new RegisterRow[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            rows[i] = new RegisterRow(start + i, values[i] ? "True" : "False", string.Empty);
        }

        return rows;
    }
}

/// <summary>
/// 类型化读取结果 → 展示行
/// Hex 列由解码值经 ModbusValueCodec 反推寄存器重构（编解码互逆，与原始寄存器一致）
/// </summary>
internal static class RegisterRowFormat
{
    public static RegisterRow[] FromInt16s(ushort start, short[] values)
        => Build(start, values, 1, v => v.ToString(), ModbusValueCodec.FromInt16);

    public static RegisterRow[] FromUInt16s(ushort start, ushort[] values)
        => Build(start, values, 1, v => v.ToString(), ModbusValueCodec.FromUInt16);

    public static RegisterRow[] FromInt32s(ushort start, int[] values)
        => Build(start, values, 2, v => v.ToString(), ModbusValueCodec.FromInt32);

    public static RegisterRow[] FromUInt32s(ushort start, uint[] values)
        => Build(start, values, 2, v => v.ToString(), ModbusValueCodec.FromUInt32);

    public static RegisterRow[] FromInt64s(ushort start, long[] values)
        => Build(start, values, 4, v => v.ToString(), ModbusValueCodec.FromInt64);

    public static RegisterRow[] FromUInt64s(ushort start, ulong[] values)
        => Build(start, values, 4, v => v.ToString(), ModbusValueCodec.FromUInt64);

    public static RegisterRow[] FromFloat32s(ushort start, float[] values)
        => Build(start, values, 2, v => v.ToString("G9"), ModbusValueCodec.FromFloat32);

    public static RegisterRow[] FromFloat64s(ushort start, double[] values)
        => Build(start, values, 4, v => v.ToString("G17"), ModbusValueCodec.FromFloat64);

    private static RegisterRow[] Build<T>(ushort start, T[] values, int size, Func<T, string> format, Func<T, ushort[]> encode)
    {
        var rows = new RegisterRow[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            var registers = encode(values[i]);
            rows[i] = new RegisterRow(start + i * size, format(values[i]), "0x" + string.Concat(registers.Select(r => r.ToString("X4"))));
        }

        return rows;
    }
}
