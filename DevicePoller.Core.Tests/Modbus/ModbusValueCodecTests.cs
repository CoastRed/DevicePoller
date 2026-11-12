using DevicePoller.Core.Modbus;
using Xunit;

namespace DevicePoller.Core.Tests.Modbus;

public sealed class ModbusValueCodecTests
{
    [Fact]
    public void ToFloat32_两个寄存器大端组合()
    {
        Assert.Equal(100.0f, ModbusValueCodec.ToFloat32([0x42C8, 0x0000]));
    }

    [Fact]
    public void FromFloat32_浮点拆分为两个大端寄存器()
    {
        Assert.Equal(new ushort[] { 0x42C8, 0x0000 }, ModbusValueCodec.FromFloat32(100.0f));
    }

    [Fact]
    public void ToInt32_高字在前组合()
    {
        Assert.Equal(0x00010002, ModbusValueCodec.ToInt32([0x0001, 0x0002]));
    }

    [Fact]
    public void FromInt32_负数按补码拆分()
    {
        Assert.Equal(new ushort[] { 0xFFFF, 0xFFFE }, ModbusValueCodec.FromInt32(-2));
    }

    [Fact]
    public void ToUInt32_无符号组合()
    {
        Assert.Equal(0xFFFFFFFFU, ModbusValueCodec.ToUInt32([0xFFFF, 0xFFFF]));
    }

    [Fact]
    public void ToInt16_按补码解释单寄存器()
    {
        Assert.Equal(-1, ModbusValueCodec.ToInt16([0xFFFF]));
    }

    [Fact]
    public void ToUInt64_四寄存器大端组合()
    {
        Assert.Equal(0x8000_0000_0000_0000UL, ModbusValueCodec.ToUInt64([0x8000, 0x0000, 0x0000, 0x0000]));
    }

    [Fact]
    public void ToInt64_四寄存器大端组合()
    {
        Assert.Equal(-1L, ModbusValueCodec.ToInt64([0xFFFF, 0xFFFF, 0xFFFF, 0xFFFF]));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(12345)]
    [InlineData(-6789)]
    public void Int16编解码往返一致(short value)
        => Assert.Equal(value, ModbusValueCodec.ToInt16(ModbusValueCodec.FromInt16(value)));

    [Theory]
    [InlineData(0)]
    [InlineData(65535)]
    public void UInt16编解码往返一致(ushort value)
        => Assert.Equal(value, ModbusValueCodec.ToUInt16(ModbusValueCodec.FromUInt16(value)));

    [Theory]
    [InlineData(0)]
    [InlineData(100_000)]
    [InlineData(-100_000)]
    public void Int32编解码往返一致(int value)
        => Assert.Equal(value, ModbusValueCodec.ToInt32(ModbusValueCodec.FromInt32(value)));

    [Theory]
    [InlineData(0U)]
    [InlineData(4_000_000_000U)]
    public void UInt32编解码往返一致(uint value)
        => Assert.Equal(value, ModbusValueCodec.ToUInt32(ModbusValueCodec.FromUInt32(value)));

    [Fact]
    public void Int64编解码往返一致()
    {
        var value = -1_234_567_890_123L;
        Assert.Equal(value, ModbusValueCodec.ToInt64(ModbusValueCodec.FromInt64(value)));
    }

    [Fact]
    public void UInt64编解码往返一致()
    {
        var value = ulong.MaxValue - 42;
        Assert.Equal(value, ModbusValueCodec.ToUInt64(ModbusValueCodec.FromUInt64(value)));
    }

    [Fact]
    public void Float32编解码往返一致()
    {
        var value = 1.5e10f;
        Assert.Equal(value, ModbusValueCodec.ToFloat32(ModbusValueCodec.FromFloat32(value)));
    }

    [Fact]
    public void Float64编解码往返一致()
    {
        var value = -2.718281828459045;
        Assert.Equal(value, ModbusValueCodec.ToFloat64(ModbusValueCodec.FromFloat64(value)));
    }

    [Fact]
    public void 数组解码_按各自寄存器数分块()
    {
        Assert.Equal(new short[] { -1, 1 }, ModbusValueCodec.ToInt16s([0xFFFF, 0x0001]));
        Assert.Equal(new[] { 0x00010002, 0x00030004 }, ModbusValueCodec.ToInt32s([0x0001, 0x0002, 0x0003, 0x0004]));
        Assert.Equal(new uint[] { 0xFFFFFFFF }, ModbusValueCodec.ToUInt32s([0xFFFF, 0xFFFF]));
        Assert.Equal(new float[] { 100.0f }, ModbusValueCodec.ToFloat32s([0x42C8, 0x0000]));
        Assert.Equal(new double[] { 1.5 }, ModbusValueCodec.ToFloat64s([0x3FF8, 0x0000, 0x0000, 0x0000]));
        Assert.Equal(new ulong[] { 1 }, ModbusValueCodec.ToUInt64s([0x0000, 0x0000, 0x0000, 0x0001]));
    }

    [Fact]
    public void UInt16s解码_原样返回()
    {
        Assert.Equal(new ushort[] { 1, 2, 3 }, ModbusValueCodec.ToUInt16s([1, 2, 3]));
    }
}
