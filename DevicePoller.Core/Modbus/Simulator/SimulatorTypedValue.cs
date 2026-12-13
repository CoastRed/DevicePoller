using System.Globalization;

namespace DevicePoller.Core.Modbus.Simulator;

/// <summary>
/// 模拟器类型化值编解码：原始字 × 字序 × 数据类型 ↔ 显示文本。
/// 存储只存原始 16 位字/位；字序经 RegisterWordOrderCodec 归一为标准大端（ABCD）后，
/// 再由 ModbusValueCodec 组合/拆分；本类供模拟器 UI 与测试共用
/// </summary>
public static class SimulatorTypedValue
{
    /// <summary>按字序与数据类型解码原始字（words 数量须等于类型占用寄存器数）</summary>
    public static string Decode(ushort[] rawWords, RegisterWordOrder order, RegisterDataType type)
    {
        var culture = CultureInfo.InvariantCulture;
        if (type == RegisterDataType.Bool)
        {
            return rawWords.Length > 0 && rawWords[0] != 0 ? "1" : "0";
        }

        var block = RegisterDataTypeInfo.RegisterCount(type);
        var logical = RegisterWordOrderCodec.Apply(order, rawWords, block);
        return type switch
        {
            RegisterDataType.Int16 => ModbusValueCodec.ToInt16(logical).ToString(culture),
            RegisterDataType.UInt16 => ModbusValueCodec.ToUInt16(logical).ToString(culture),
            RegisterDataType.Int32 => ModbusValueCodec.ToInt32(logical).ToString(culture),
            RegisterDataType.UInt32 => ModbusValueCodec.ToUInt32(logical).ToString(culture),
            RegisterDataType.Int64 => ModbusValueCodec.ToInt64(logical).ToString(culture),
            RegisterDataType.UInt64 => ModbusValueCodec.ToUInt64(logical).ToString(culture),
            RegisterDataType.Float32 => ModbusValueCodec.ToFloat32(logical).ToString("G9", culture),
            _ => ModbusValueCodec.ToFloat64(logical).ToString("G17", culture),
        };
    }

    /// <summary>
    /// 将显示文本编码为“按字序应用后的原始字”（可直接写入存储/缓冲）；
    /// 解析失败或超出类型范围时返回 null
    /// </summary>
    /// <summary>将 decimal 数值编码为目标类型与字序（解析失败或超出类型范围时返回 null）</summary>
    public static ushort[]? Encode(decimal value, RegisterWordOrder order, RegisterDataType type)
        => Encode(value.ToString(System.Globalization.CultureInfo.InvariantCulture), order, type);

    public static ushort[]? Encode(string text, RegisterWordOrder order, RegisterDataType type)
    {
        var culture = CultureInfo.InvariantCulture;
        ushort[] logical;
        try
        {
            switch (type)
            {
                case RegisterDataType.Bool:
                    var bit = bool.Parse(text);
                    logical = ModbusValueCodec.FromUInt16(bit ? (ushort)1 : (ushort)0);
                    break;
                case RegisterDataType.Int16:
                    logical = ModbusValueCodec.FromInt16(short.Parse(text, culture));
                    break;
                case RegisterDataType.UInt16:
                    logical = ModbusValueCodec.FromUInt16(ushort.Parse(text, culture));
                    break;
                case RegisterDataType.Int32:
                    logical = ModbusValueCodec.FromInt32(int.Parse(text, culture));
                    break;
                case RegisterDataType.UInt32:
                    logical = ModbusValueCodec.FromUInt32(uint.Parse(text, culture));
                    break;
                case RegisterDataType.Int64:
                    logical = ModbusValueCodec.FromInt64(long.Parse(text, culture));
                    break;
                case RegisterDataType.UInt64:
                    logical = ModbusValueCodec.FromUInt64(ulong.Parse(text, culture));
                    break;
                case RegisterDataType.Float32:
                    var f32 = (float)double.Parse(text, culture);
                    if (float.IsInfinity(f32))
                    {
                        return null;
                    }

                    logical = ModbusValueCodec.FromFloat32(f32);
                    break;
                default:
                    logical = ModbusValueCodec.FromFloat64(double.Parse(text, culture));
                    break;
            }
        }
        catch (FormatException)
        {
            return null;
        }
        catch (OverflowException)
        {
            return null;
        }
        catch (ArgumentException)
        {
            return null;
        }

        var block = RegisterDataTypeInfo.RegisterCount(type);
        return RegisterWordOrderCodec.Apply(order, logical, block);
    }
}
