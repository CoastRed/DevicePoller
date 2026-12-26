using DevicePoller.Core.Modbus;
using DevicePoller.Core.Polling;
using Xunit;

namespace DevicePoller.Core.Tests.Modbus;

public sealed class PointValueTransformTests
{
    private static PointValue Registers(params ushort[] registers) => new(false, registers);

    [Fact]
    public void 缺省配置_视为无换算()
        => Assert.True(PointValueTransform.Identity.IsIdentity);

    [Theory]
    [InlineData("0.1", "0", "", 235, "23.5")]
    [InlineData("0.1", "0", "", 230, "23.0")]
    [InlineData("0.1", "-40", "℃", 650, "25.0 ℃")]
    [InlineData("1", "0", "kPa", 12, "12 kPa")]
    public void 整数_按倍率偏移单位显示(string scale, string offset, string unit, ushort raw, string expected)
    {
        var transform = Parse(scale, offset, unit);

        Assert.Equal(expected, transform.Format(RegisterDataType.UInt16, Registers(raw), raw.ToString()));
    }

    [Fact]
    public void 小数位_固定显示位数()
        => Assert.Equal("23.50", Parse("0.1", decimals: "2").Format(RegisterDataType.Int16, Registers(235), "235"));

    [Fact]
    public void 浮点_换算结果不带精度尾巴()
    {
        var registers = ModbusValueCodec.FromFloat32(0.3f);

        Assert.Equal("3", Parse("10").Format(RegisterDataType.Float32, Registers(registers), "0.300000012"));
    }

    [Fact]
    public void 长整数_换算不丢精度()
    {
        var registers = ModbusValueCodec.FromInt64(9_007_199_254_740_993);
        var transform = Parse(offset: "1");

        Assert.Equal("9007199254740994", transform.Format(RegisterDataType.Int64, Registers(registers), "x"));
        Assert.True(transform.TryToRaw("9007199254740994", RegisterDataType.Int64, out var values));
        Assert.Equal(9_007_199_254_740_993, ((long[])values)[0]);
    }

    [Theory]
    [InlineData("25.5", 255)]
    [InlineData("25.55", 256)]
    [InlineData("-0.05", -1)]
    public void 反向换算_整数四舍五入(string text, short expected)
    {
        Assert.True(Parse("0.1").TryToRaw(text, RegisterDataType.Int16, out var values));
        Assert.Equal(expected, ((short[])values)[0]);
    }

    [Theory]
    [InlineData(RegisterDataType.Int16, "3276.8")]
    [InlineData(RegisterDataType.UInt16, "-0.1")]
    [InlineData(RegisterDataType.UInt64, "1e30")]
    [InlineData(RegisterDataType.Int16, "abc")]
    [InlineData(RegisterDataType.Int16, "1,2")]
    public void 反向换算_越界或非法输入拒绝(RegisterDataType type, string text)
        => Assert.False(Parse("0.1").TryToRaw(text, type, out _));

    [Fact]
    public void 反向换算_浮点超出单精度范围拒绝()
        => Assert.False(Parse("0.1").TryToRaw("1e39", RegisterDataType.Float32, out _));

    [Fact]
    public void 无换算_写值解析与原有规则一致()
    {
        Assert.False(PointValueTransform.Identity.TryToRaw("1.5", RegisterDataType.Int16, out _));
        Assert.True(PointValueTransform.Identity.TryToRaw("15", RegisterDataType.Int16, out var values));
        Assert.Equal((short)15, ((short[])values)[0]);
    }

    [Theory]
    [InlineData(0, "True")]
    [InlineData(1, "False")]
    [InlineData(2, "True")]
    [InlineData(15, "False")]
    public void 位号_解析为开关量(int bit, string expected)
    {
        var transform = new PointValueTransform { BitIndex = bit };

        Assert.Equal(expected, transform.Format(RegisterDataType.UInt16, Registers(0b0101), "5"));
    }

    [Theory]
    [InlineData(0, "停止")]
    [InlineData(1, "运行")]
    [InlineData(7, "7")]
    public void 枚举_按原始值映射(ushort raw, string expected)
    {
        var transform = Parse(enumMap: "0=停止, 1＝运行");

        Assert.Equal(expected, transform.Format(RegisterDataType.UInt16, Registers(raw), raw.ToString()));
    }

    [Fact]
    public void 枚举_适用于位与线圈()
    {
        var map = "0=关；1=开";

        Assert.Equal("开", new PointValueTransform { BitIndex = 0, EnumMap = map }.Format(RegisterDataType.UInt16, Registers(1), "1"));
        Assert.Equal("关", new PointValueTransform { EnumMap = map }.Format(RegisterDataType.Bool, new PointValue(false, []), "False"));
    }

    [Theory]
    [InlineData("0", "0", "", "", "", "Val_Scale")]
    [InlineData("x", "0", "", "", "", "Val_Scale")]
    [InlineData("1", "x", "", "", "", "Val_Offset")]
    [InlineData("1", "0", "11", "", "", "Val_Decimals")]
    [InlineData("1", "0", "", "16", "", "Val_BitIndex")]
    [InlineData("1", "0", "", "", "0=a,0=b", "Val_EnumMap")]
    [InlineData("1", "0", "", "", "停止", "Val_EnumMap")]
    public void 解析_非法配置给出错误键(string scale, string offset, string decimals, string bit, string map, string expected)
    {
        Assert.False(PointValueTransform.TryParse(scale, offset, "", decimals, bit, map, out _, out var errorKey));
        Assert.Equal(expected, errorKey);
    }

    [Fact]
    public void 归一化_位区只保留枚举_非16位丢弃位号()
    {
        var full = new PointValueTransform { Scale = 2, Unit = "V", Decimals = 1, BitIndex = 3, EnumMap = "0=a" };

        Assert.Equal(new PointValueTransform { EnumMap = "0=a" }, full.Normalize(ModbusFunctionCode.ReadCoils, RegisterDataType.Bool));
        Assert.Equal(new PointValueTransform { BitIndex = 3, EnumMap = "0=a" }, full.Normalize(ModbusFunctionCode.ReadHoldingRegisters, RegisterDataType.UInt16));
        Assert.Null(full.Normalize(ModbusFunctionCode.ReadHoldingRegisters, RegisterDataType.Int32).BitIndex);
        Assert.Equal(1m, new PointValueTransform { Scale = 0 }.Normalize(ModbusFunctionCode.ReadHoldingRegisters, RegisterDataType.Int16).Scale);
    }

    private static PointValueTransform Parse(
        string scale = "1", string offset = "0", string unit = "", string decimals = "", string bit = "", string enumMap = "")
    {
        Assert.True(PointValueTransform.TryParse(scale, offset, unit, decimals, bit, enumMap, out var transform, out var errorKey), errorKey);
        return transform;
    }
}
