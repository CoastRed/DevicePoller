using DevicePoller.Core.Modbus;

namespace DevicePoller.Localization;

/// <summary>枚举值到资源键前缀的映射规则</summary>
public static class LocalizationEnumKeys
{
    /// <summary>构建与 Strings.resx 键名一致的枚举资源键</summary>
    public static string Build(Enum value, string? prefix) => value switch
    {
        ModbusFunctionCode code => "FC_" + code,
        RegisterDataType type => "DT_" + type,
        _ => (prefix ?? string.Empty) + value.GetType().Name + "_" + value,
    };
}