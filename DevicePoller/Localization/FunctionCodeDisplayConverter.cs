using Avalonia.Data.Converters;
using DevicePoller.Core.Modbus;
using System.Globalization;

namespace DevicePoller.Localization;

/// <summary>功能码 → 本地化显示名（"01 读线圈" 等）转换器</summary>
public sealed class FunctionCodeDisplayConverter : IValueConverter
{
    /// <summary>全局单例（XAML x:Static 引用）</summary>
    public static FunctionCodeDisplayConverter Instance { get; } = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is ModbusFunctionCode code
            ? Strings.Get("FC_" + code)
            : string.Empty;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException("功能码显示名不支持反向转换");
}
