using System.Globalization;
using Avalonia.Data.Converters;
using DevicePoller.Core.Modbus;

namespace DevicePoller.Localization;

/// <summary>寄存器排列方式 → 显示名转换器（直接输出 ABCD/BADC/CDAB/DCBA）</summary>
public sealed class WordOrderDisplayConverter : IValueConverter
{
    /// <summary>全局单例（XAML x:Static 引用）</summary>
    public static WordOrderDisplayConverter Instance { get; } = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is RegisterWordOrder order
            ? order.ToString().ToUpperInvariant()
            : string.Empty;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException("排列方式显示名不支持反向转换");
}