using System.Globalization;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Media;
using DevicePoller.Core.Socket;
using DevicePoller.Localization;

namespace DevicePoller.Views;

/// <summary>网络调试会话类型 → 本地化显示名</summary>
public sealed class SocketKindDisplayConverter : IValueConverter
{
    /// <summary>单例（XAML 静态引用）</summary>
    public static readonly SocketKindDisplayConverter Instance = new();

    /// <summary>枚举值转本地化文本</summary>
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is SocketSessionKind kind
            ? LangStrings.Get(kind switch
            {
                SocketSessionKind.TcpServer => "Socket_KindTcpServer",
                SocketSessionKind.TcpClient => "Socket_KindTcpClient",
                _ => "Socket_KindUdp",
            })
            : BindingOperations.DoNothing;

    /// <summary>不支持反向转换</summary>
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>网络调试会话类型 → TCP 参数区可见性</summary>
public sealed class SocketKindToTcpVisibilityConverter : IValueConverter
{
    /// <summary>单例（XAML 静态引用）</summary>
    public static readonly SocketKindToTcpVisibilityConverter Instance = new();

    /// <summary>TCP 服务端 / 客户端返回 true</summary>
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is SocketSessionKind.TcpServer or SocketSessionKind.TcpClient;

    /// <summary>不支持反向转换</summary>
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>网络调试会话类型 → UDP 参数区可见性</summary>
public sealed class SocketKindToUdpVisibilityConverter : IValueConverter
{
    /// <summary>单例（XAML 静态引用）</summary>
    public static readonly SocketKindToUdpVisibilityConverter Instance = new();

    /// <summary>UDP 会话返回 true</summary>
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is SocketSessionKind.Udp;

    /// <summary>不支持反向转换</summary>
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>日志方向 → 箭头颜色（接收绿色，发送蓝色）</summary>
public sealed class SocketDirectionToBrushConverter : IValueConverter
{
    /// <summary>单例（XAML 静态引用）</summary>
    public static readonly SocketDirectionToBrushConverter Instance = new();

    /// <summary>接收方向返回绿色</summary>
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is true ? Brushes.MediumSeaGreen : Brushes.DodgerBlue;

    /// <summary>不支持反向转换</summary>
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}