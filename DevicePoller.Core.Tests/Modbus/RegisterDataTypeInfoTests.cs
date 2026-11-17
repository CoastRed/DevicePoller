using DevicePoller.Core.Modbus;
using Xunit;

namespace DevicePoller.Core.Tests.Modbus;

public sealed class RegisterDataTypeInfoTests
{
    [Theory]
    [InlineData(RegisterDataType.Int16, "short")]
    [InlineData(RegisterDataType.UInt16, "ushort")]
    [InlineData(RegisterDataType.Int32, "int")]
    [InlineData(RegisterDataType.UInt32, "uint")]
    [InlineData(RegisterDataType.Int64, "long")]
    [InlineData(RegisterDataType.UInt64, "ulong")]
    [InlineData(RegisterDataType.Float32, "float")]
    [InlineData(RegisterDataType.Float64, "double")]
    [InlineData(RegisterDataType.Bool, "bool")]
    public void ShortName_返回类型简称(RegisterDataType type, string expected)
        => Assert.Equal(expected, RegisterDataTypeInfo.ShortName(type));

    [Fact]
    public void RegisterCount_位类型占用单个寄存器位()
        => Assert.Equal(1, RegisterDataTypeInfo.RegisterCount(RegisterDataType.Bool));
}
