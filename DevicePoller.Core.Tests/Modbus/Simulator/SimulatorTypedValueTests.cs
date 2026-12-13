using DevicePoller.Core.Modbus;
using Xunit;
using DevicePoller.Core.Modbus.Simulator;

namespace DevicePoller.Core.Tests.Modbus.Simulator;

public sealed class SimulatorTypedValueTests
{
    [Fact]
    public void Decode_UInt16_与字序无关()
    {
        foreach (var order in Enum.GetValues<RegisterWordOrder>())
        {
            Assert.Equal("1234", SimulatorTypedValue.Decode([1234], order, RegisterDataType.UInt16));
        }
    }

    [Fact]
    public void Decode_Int32_ABCD_标准大端()
    {
        Assert.Equal("305419896", SimulatorTypedValue.Decode([0x1234, 0x5678], RegisterWordOrder.ABCD, RegisterDataType.Int32));
    }

    [Fact]
    public void Decode_Int32_CDAB_块内相邻字互换()
    {
        // CDAB：两个字互换 → 高字 0x5678、低字 0x1234
        Assert.Equal(0x56781234.ToString(System.Globalization.CultureInfo.InvariantCulture),
            SimulatorTypedValue.Decode([0x1234, 0x5678], RegisterWordOrder.CDAB, RegisterDataType.Int32));
    }

    [Fact]
    public void EncodeDecode_Float32_ABCD_文本往返保持位一致()
    {
        var words = SimulatorTypedValue.Encode("123.456", RegisterWordOrder.ABCD, RegisterDataType.Float32);
        Assert.NotNull(words);

        // G9 解码文本再编码，必须得到相同原始字（位级无损往返）
        var text = SimulatorTypedValue.Decode(words, RegisterWordOrder.ABCD, RegisterDataType.Float32);
        var words2 = SimulatorTypedValue.Encode(text, RegisterWordOrder.ABCD, RegisterDataType.Float32);
        Assert.NotNull(words2);
        Assert.Equal(words, words2);
    }

    [Fact]
    public void EncodeDecode_Float32_CDAB_文本往返保持位一致()
    {
        var words = SimulatorTypedValue.Encode("-78.9", RegisterWordOrder.CDAB, RegisterDataType.Float32);
        Assert.NotNull(words);

        var text = SimulatorTypedValue.Decode(words, RegisterWordOrder.CDAB, RegisterDataType.Float32);
        var words2 = SimulatorTypedValue.Encode(text, RegisterWordOrder.CDAB, RegisterDataType.Float32);
        Assert.NotNull(words2);
        Assert.Equal(words, words2);
    }

    [Fact]
    public void EncodeDecode_Float64_DCBA_按字序往返()
    {
        const double value = 1234.5678;
        var words = SimulatorTypedValue.Encode(value.ToString(System.Globalization.CultureInfo.InvariantCulture),
            RegisterWordOrder.DCBA, RegisterDataType.Float64);
        Assert.NotNull(words);
        Assert.Equal(4, words.Length);
        Assert.Equal(value.ToString(System.Globalization.CultureInfo.InvariantCulture),
            SimulatorTypedValue.Decode(words, RegisterWordOrder.DCBA, RegisterDataType.Float64));
    }

    [Fact]
    public void Encode_解析失败或溢出返回Null()
    {
        Assert.Null(SimulatorTypedValue.Encode("abc", RegisterWordOrder.ABCD, RegisterDataType.UInt16));
        Assert.Null(SimulatorTypedValue.Encode("40000", RegisterWordOrder.ABCD, RegisterDataType.Int16));
        Assert.Null(SimulatorTypedValue.Encode("1e300", RegisterWordOrder.ABCD, RegisterDataType.Float32));
    }

    [Fact]
    public void Encode_Bool_返回01字()
    {
        Assert.Equal((ushort)1, SimulatorTypedValue.Encode("True", RegisterWordOrder.ABCD, RegisterDataType.Bool)![0]);
        Assert.Equal((ushort)0, SimulatorTypedValue.Encode("False", RegisterWordOrder.ABCD, RegisterDataType.Bool)![0]);
    }

    [Fact]
    public void 编码后再解码_BADC_与ABCD各自往返一致()
    {
        const int value = -12345678;
        foreach (var order in new[] { RegisterWordOrder.ABCD, RegisterWordOrder.BADC, RegisterWordOrder.CDAB, RegisterWordOrder.DCBA })
        {
            var words = SimulatorTypedValue.Encode(value.ToString(System.Globalization.CultureInfo.InvariantCulture), order, RegisterDataType.Int32);
            Assert.NotNull(words);
            Assert.Equal(value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                SimulatorTypedValue.Decode(words, order, RegisterDataType.Int32));
        }
    }
}
