using System.Globalization;
using DevicePoller.Core.Polling;

namespace DevicePoller.Core.Modbus;

/// <summary>
/// 监控点位的工程值换算与状态解析：显示值 = 原始值 × 倍率 + 偏移；
/// 位号把 16 位寄存器的某一位解释为开关量，枚举把原始整数值映射为文字
/// </summary>
public sealed record PointValueTransform
{
    private const int MaxDecimals = 10;
    private static readonly char[] EnumEntrySeparators = [',', '，', ';', '；'];
    private static readonly char[] EnumValueSeparators = ['=', '＝'];

    public static PointValueTransform Identity { get; } = new();

    #region 配置项

    public decimal Scale { get; init; } = 1m;

    public decimal Offset { get; init; }

    public string Unit { get; init; } = string.Empty;

    /// <summary>显示的小数位；null 表示按数值本身显示</summary>
    public int? Decimals { get; init; }

    /// <summary>位号 0～15；null 表示按整个值解析</summary>
    public int? BitIndex { get; init; }

    /// <summary>枚举映射文本，如 "0=停止, 1=运行"</summary>
    public string EnumMap { get; init; } = string.Empty;

    public bool HasScaling => Scale != 1m || Offset != 0m;

    public bool IsIdentity
        => !HasScaling && Unit.Length == 0 && Decimals is null && BitIndex is null && EnumMap.Length == 0;

    #endregion

    #region 配置解析

    /// <summary>从界面或表格文本解析配置；倍率、偏移留空取缺省值。失败时给出本地化资源键</summary>
    public static bool TryParse(
        string scale,
        string offset,
        string unit,
        string decimals,
        string bitIndex,
        string enumMap,
        out PointValueTransform transform,
        out string errorKey)
    {
        transform = Identity;
        var scaleValue = 1m;
        var offsetValue = 0m;
        int? decimalsValue = null;
        int? bitValue = null;

        if (!string.IsNullOrWhiteSpace(scale) && (!TryParseNumber(scale, out scaleValue) || scaleValue == 0m))
        {
            errorKey = "Val_Scale";
        }
        else if (!string.IsNullOrWhiteSpace(offset) && !TryParseNumber(offset, out offsetValue))
        {
            errorKey = "Val_Offset";
        }
        else if (!TryParseOptional(decimals, MaxDecimals, out decimalsValue))
        {
            errorKey = "Val_Decimals";
        }
        else if (!TryParseOptional(bitIndex, 15, out bitValue))
        {
            errorKey = "Val_BitIndex";
        }
        else if (!TryParseEnumMap(enumMap, out _))
        {
            errorKey = "Val_EnumMap";
        }
        else
        {
            transform = new PointValueTransform
            {
                Scale = scaleValue,
                Offset = offsetValue,
                Unit = unit.Trim(),
                Decimals = decimalsValue,
                BitIndex = bitValue,
                EnumMap = enumMap.Trim(),
            };
            errorKey = string.Empty;
            return true;
        }

        return false;
    }

    /// <summary>位号只适用于寄存器区的 16 位类型</summary>
    public static bool SupportsBit(ModbusFunctionCode functionCode, RegisterDataType dataType)
        => functionCode is ModbusFunctionCode.ReadHoldingRegisters or ModbusFunctionCode.ReadInputRegisters
           && dataType is RegisterDataType.Int16 or RegisterDataType.UInt16;

    /// <summary>按点位的区与类型丢弃不适用的配置；手工改过的工程文件也经此兜底</summary>
    public PointValueTransform Normalize(ModbusFunctionCode functionCode, RegisterDataType dataType)
    {
        var enumMap = EnumMap?.Trim() ?? string.Empty;
        if (functionCode is ModbusFunctionCode.ReadCoils or ModbusFunctionCode.ReadDiscreteInputs)
        {
            return new PointValueTransform { EnumMap = enumMap };
        }

        if (BitIndex is >= 0 and <= 15 && SupportsBit(functionCode, dataType))
        {
            return new PointValueTransform { BitIndex = BitIndex, EnumMap = enumMap };
        }

        return this with
        {
            Scale = Scale == 0m ? 1m : Scale,
            Unit = Unit?.Trim() ?? string.Empty,
            Decimals = Decimals is >= 0 and <= MaxDecimals ? Decimals : null,
            BitIndex = null,
            EnumMap = enumMap,
        };
    }

    #endregion

    #region 显示与写值换算

    /// <summary>把读取结果格式化为显示值；rawText 是不做任何换算时的显示文本</summary>
    public string Format(RegisterDataType dataType, PointValue value, string rawText)
    {
        if (BitIndex is { } bit)
        {
            var on = (value.Registers[0] >> bit & 1) != 0;
            return Label(on ? 1 : 0) ?? (on ? "True" : "False");
        }

        if (dataType == RegisterDataType.Bool)
        {
            return Label(value.Bit ? 1 : 0) ?? rawText;
        }

        var integer = ToInteger(dataType, value.Registers);
        if (integer is { } code && Label(code) is { } label)
        {
            return label;
        }

        var text = !HasScaling && Decimals is null
            ? rawText
            : FormatNumber(dataType, integer, integer is null ? ToFloating(dataType, value.Registers) : 0);
        return WithUnit(text);
    }

    /// <summary>已换算为原始值的单值数组对应的工程值文本（写入结果提示用）</summary>
    public string FormatWritten(RegisterDataType dataType, Array values)
    {
        var raw = values.GetValue(0)!;
        if (!HasScaling)
        {
            return Convert.ToString(raw, CultureInfo.InvariantCulture)!;
        }

        return dataType is RegisterDataType.Float32 or RegisterDataType.Float64
            ? FormatNumber(dataType, null, Convert.ToDouble(raw, CultureInfo.InvariantCulture))
            : FormatNumber(dataType, Convert.ToDecimal(raw, CultureInfo.InvariantCulture), 0);
    }

    /// <summary>把工程值文本反算为原始值的单值数组；整数类型四舍五入，超出类型范围返回 false</summary>
    public bool TryToRaw(string text, RegisterDataType dataType, out Array values)
    {
        if (!HasScaling)
        {
            return RegisterValueText.TryParse(text, dataType, out values) && values.Length == 1;
        }

        values = Array.Empty<ushort>();
        if (dataType is RegisterDataType.Float32 or RegisterDataType.Float64)
        {
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var floating))
            {
                return false;
            }

            var raw = (floating - (double)Offset) / (double)Scale;
            if (dataType == RegisterDataType.Float32)
            {
                if (!float.IsFinite((float)raw))
                {
                    return false;
                }

                values = new[] { (float)raw };
                return true;
            }

            if (!double.IsFinite(raw))
            {
                return false;
            }

            values = new[] { raw };
            return true;
        }

        if (!TryParseNumber(text, out var engineering))
        {
            return false;
        }

        decimal rounded;
        try
        {
            rounded = Math.Round((engineering - Offset) / Scale, MidpointRounding.AwayFromZero);
        }
        catch (OverflowException)
        {
            return false;
        }

        Array? typed = dataType switch
        {
            RegisterDataType.Int16 when rounded is >= short.MinValue and <= short.MaxValue => new[] { (short)rounded },
            RegisterDataType.UInt16 when rounded is >= ushort.MinValue and <= ushort.MaxValue => new[] { (ushort)rounded },
            RegisterDataType.Int32 when rounded >= int.MinValue && rounded <= int.MaxValue => new[] { (int)rounded },
            RegisterDataType.UInt32 when rounded >= uint.MinValue && rounded <= uint.MaxValue => new[] { (uint)rounded },
            RegisterDataType.Int64 when rounded >= long.MinValue && rounded <= long.MaxValue => new[] { (long)rounded },
            RegisterDataType.UInt64 when rounded >= ulong.MinValue && rounded <= ulong.MaxValue => new[] { (ulong)rounded },
            _ => null,
        };
        if (typed is null)
        {
            return false;
        }

        values = typed;
        return true;
    }

    /// <summary>读取结果对应的数值工程值：位与线圈为 0/1；超出长整型范围的整数保留为文本</summary>
    public object ToHistoryValue(RegisterDataType dataType, PointValue value)
    {
        if (BitIndex is { } bit)
        {
            return (long)(value.Registers[0] >> bit & 1);
        }

        if (dataType == RegisterDataType.Bool)
        {
            return value.Bit ? 1L : 0L;
        }

        if (ToInteger(dataType, value.Registers) is not { } integer)
        {
            return ToFloating(dataType, value.Registers) * (double)Scale + (double)Offset;
        }

        if (HasScaling)
        {
            return (double)integer * (double)Scale + (double)Offset;
        }

        return integer <= long.MaxValue ? (long)integer : integer.ToString(CultureInfo.InvariantCulture);
    }

    #endregion

    #region 私有辅助

    private static bool TryParseNumber(string text, out decimal value)
        => decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);

    private static bool TryParseOptional(string text, int max, out int? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) || parsed < 0 || parsed > max)
        {
            return false;
        }

        value = parsed;
        return true;
    }

    private static bool TryParseEnumMap(string text, out Dictionary<decimal, string> map)
    {
        map = [];
        foreach (var entry in text.Split(EnumEntrySeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = entry.Split(EnumValueSeparators, 2, StringSplitOptions.TrimEntries);
            if (parts.Length != 2
                || parts[1].Length == 0
                || !long.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var key)
                || !map.TryAdd(key, parts[1]))
            {
                return false;
            }
        }

        return true;
    }

    private string? Label(decimal code)
        => EnumMap.Length > 0 && TryParseEnumMap(EnumMap, out var map) ? map.GetValueOrDefault(code) : null;

    private string WithUnit(string text) => Unit.Length == 0 ? text : $"{text} {Unit}";

    private static decimal? ToInteger(RegisterDataType dataType, ushort[] registers) => dataType switch
    {
        RegisterDataType.Int16 => ModbusValueCodec.ToInt16(registers),
        RegisterDataType.UInt16 => ModbusValueCodec.ToUInt16(registers),
        RegisterDataType.Int32 => ModbusValueCodec.ToInt32(registers),
        RegisterDataType.UInt32 => ModbusValueCodec.ToUInt32(registers),
        RegisterDataType.Int64 => ModbusValueCodec.ToInt64(registers),
        RegisterDataType.UInt64 => ModbusValueCodec.ToUInt64(registers),
        _ => null,
    };

    private static double ToFloating(RegisterDataType dataType, ushort[] registers)
        => dataType == RegisterDataType.Float32 ? ModbusValueCodec.ToFloat32(registers) : ModbusValueCodec.ToFloat64(registers);

    // 整数用 decimal 计算以免丢失 64 位精度；浮点按类型的有效位数截断换算产生的尾差
    private string FormatNumber(RegisterDataType dataType, decimal? integer, double floating)
    {
        var format = Decimals is { } digits ? "F" + digits.ToString(CultureInfo.InvariantCulture) : null;
        if (integer is { } value)
        {
            try
            {
                return (value * Scale + Offset).ToString(format, CultureInfo.InvariantCulture);
            }
            catch (OverflowException)
            {
                return ((double)value * (double)Scale + (double)Offset).ToString(format, CultureInfo.InvariantCulture);
            }
        }

        var scaled = floating * (double)Scale + (double)Offset;
        return scaled.ToString(format ?? (dataType == RegisterDataType.Float32 ? "G7" : "G15"), CultureInfo.InvariantCulture);
    }

    #endregion
}
