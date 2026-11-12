using System.Globalization;
using Avalonia.Data.Converters;
using DevicePoller.Core.Modbus;

namespace DevicePoller.Localization;

/// <summary>寄存器解码类型 → 本地化显示名转换器</summary>
public sealed class DataTypeDisplayConverter : IValueConverter
{
    /// <summary>全局单例（XAML x:Static 引用）</summary>
    public static DataTypeDisplayConverter Instance { get; } = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is RegisterDataType type
            ? Strings.Get("DT_" + type)
            : string.Empty;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException("数据类型显示名不支持反向转换");
}