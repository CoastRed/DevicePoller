namespace DevicePoller.Core.Modbus;

/// <summary>类型化读取的寄存器目标区</summary>
public enum RegisterArea
{
    /// <summary>保持寄存器区（4xxxx，可读写）</summary>
    Holding,

    /// <summary>输入寄存器区（3xxxx，只读）</summary>
    Input,
}

/// <summary>寄存器解码数据类型（多寄存器值的组合方式）</summary>
public enum RegisterDataType
{
    /// <summary>16 位有符号整数（1 寄存器）</summary>
    Int16,

    /// <summary>16 位无符号整数（1 寄存器）</summary>
    UInt16,

    /// <summary>32 位有符号整数（2 寄存器）</summary>
    Int32,

    /// <summary>32 位无符号整数（2 寄存器）</summary>
    UInt32,

    /// <summary>32 位浮点数（2 寄存器）</summary>
    Float32,

    /// <summary>64 位有符号整数（4 寄存器）</summary>
    Int64,

    /// <summary>64 位无符号整数（4 寄存器）</summary>
    UInt64,

    /// <summary>64 位浮点数（4 寄存器）</summary>
    Float64,

    /// <summary>位（线圈/离散输入区专用，无寄存器组合）</summary>
    Bool,
}

/// <summary>寄存器数据类型辅助</summary>
public static class RegisterDataTypeInfo
{
    /// <summary>各数据类型占用的寄存器数（连续点位的地址步进依据）</summary>
    public static int RegisterCount(RegisterDataType type) => type switch
    {
        RegisterDataType.Int16 or RegisterDataType.UInt16 or RegisterDataType.Bool => 1,
        RegisterDataType.Int32 or RegisterDataType.UInt32 or RegisterDataType.Float32 => 2,
        _ => 4,
    };

    /// <summary>数据类型简称（C# 类型名，用于表格紧凑展示）</summary>
    public static string ShortName(RegisterDataType type) => type switch
    {
        RegisterDataType.Bool => "bool",
        RegisterDataType.Int16 => "short",
        RegisterDataType.UInt16 => "ushort",
        RegisterDataType.Int32 => "int",
        RegisterDataType.UInt32 => "uint",
        RegisterDataType.Int64 => "long",
        RegisterDataType.UInt64 => "ulong",
        RegisterDataType.Float32 => "float",
        _ => "double",
    };
}