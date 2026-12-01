using DevicePoller.Core.Modbus;
using DevicePoller.Localization;
using Xunit;

namespace DevicePoller.Core.Tests.Localization;

public sealed class LocalizationEnumKeysTests
{
    [Theory]
    [InlineData(ModbusFunctionCode.ReadCoils, "FC_ReadCoils")]
    [InlineData(ModbusFunctionCode.ReadInputRegisters, "FC_ReadInputRegisters")]
    [InlineData(ModbusFunctionCode.WriteHoldingRegisters, "FC_WriteHoldingRegisters")]
    public void 功能码枚举_映射到资源键(ModbusFunctionCode value, string expected)
    {
        Assert.Equal(expected, LocalizationEnumKeys.Build(value, string.Empty));
    }

    [Theory]
    [InlineData(RegisterDataType.Bool, "DT_Bool")]
    [InlineData(RegisterDataType.Float32, "DT_Float32")]
    [InlineData(RegisterDataType.UInt64, "DT_UInt64")]
    public void 数据类型枚举_映射到资源键(RegisterDataType value, string expected)
    {
        Assert.Equal(expected, LocalizationEnumKeys.Build(value, string.Empty));
    }

    [Fact]
    public void 未映射枚举_按默认规则生成键()
    {
        var value = RegisterWordOrder.BADC;

        var actual = LocalizationEnumKeys.Build(value, "Prefix_");

        Assert.Equal("Prefix_RegisterWordOrder_BADC", actual);
    }
}