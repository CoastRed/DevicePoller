using DevicePoller.Core.Modbus;
using DevicePoller.Core.Polling;

namespace DevicePoller.Models;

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

    /// <summary>解析逗号分隔的写值（按数据类型给出强类型数组；实现委托 Core 统一解析）</summary>
    public static bool TryParseValues(string text, RegisterDataType dataType, out Array values)
        => RegisterValueText.TryParse(text, dataType, out values);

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

    /// <summary>解析线圈布尔文本（接受 0/1/True/False）</summary>
    public static bool TryParseBool(string text, out bool value)
    {
        switch (text.Trim().ToLowerInvariant())
        {
            case "0":
            case "false":
                value = false;
                return true;
            case "1":
            case "true":
                value = true;
                return true;
            default:
                value = false;
                return false;
        }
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
    /// <summary>轮询结果 → 展示行；寄存器区的 Bool 为历史无效组合，按 Int16 解释</summary>
    public static RegisterRow From(PollPointSpec spec, PointValue value)
    {
        if (spec.IsBit)
        {
            return new RegisterRow(spec.Address, value.Bit ? "True" : "False", string.Empty);
        }

        var start = spec.Address;
        ReadOnlySpan<ushort> regs = value.Registers;
        return (spec.DataType switch
        {
            RegisterDataType.UInt16 => FromUInt16s(start, ModbusValueCodec.ToUInt16s(regs)),
            RegisterDataType.Int32 => FromInt32s(start, ModbusValueCodec.ToInt32s(regs)),
            RegisterDataType.UInt32 => FromUInt32s(start, ModbusValueCodec.ToUInt32s(regs)),
            RegisterDataType.Int64 => FromInt64s(start, ModbusValueCodec.ToInt64s(regs)),
            RegisterDataType.UInt64 => FromUInt64s(start, ModbusValueCodec.ToUInt64s(regs)),
            RegisterDataType.Float32 => FromFloat32s(start, ModbusValueCodec.ToFloat32s(regs)),
            RegisterDataType.Float64 => FromFloat64s(start, ModbusValueCodec.ToFloat64s(regs)),
            _ => FromInt16s(start, ModbusValueCodec.ToInt16s(regs)),
        })[0];
    }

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