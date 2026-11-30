using DevicePoller.Core.Modbus;
using Xunit;

namespace DevicePoller.Core.Tests.Modbus;

public sealed class RegisterValueTextTests
{
    [Fact]
    public void 有符号整数_按逗号解析为强类型数组()
    {
        var ok = RegisterValueText.TryParse("-3, 7", RegisterDataType.Int16, out var values);

        Assert.True(ok);
        Assert.Equal(new short[] { -3, 7 }, values);
    }

    [Fact]
    public void 浮点数_使用不变区域性解析()
    {
        var ok = RegisterValueText.TryParse("1.5,-2.25", RegisterDataType.Float32, out var values);

        Assert.True(ok);
        Assert.Equal(new float[] { 1.5f, -2.25f }, values);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("1,2.5")]
    public void 非法输入_返回失败(string text)
    {
        Assert.False(RegisterValueText.TryParse(text, RegisterDataType.Int32, out var values));
        Assert.Empty(values);
    }

    [Fact]
    public void 位区数据类型_解析器不受理由调用方按位值处理()
    {
        Assert.False(RegisterValueText.TryParse("1", RegisterDataType.Bool, out _));
    }
}