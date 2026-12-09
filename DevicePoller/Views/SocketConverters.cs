using System.Globalization;
using Avalonia.Data;
using Avalonia.Data.Converters;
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

/// <summary>发送附加校验模式 → 本地化显示名</summary>
public sealed class SendChecksumDisplayConverter : IValueConverter
{
    /// <summary>单例（XAML 静态引用）</summary>
    public static readonly SendChecksumDisplayConverter Instance = new();

    /// <summary>枚举值转本地化文本</summary>
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is SendChecksumMode mode
            ? LangStrings.Get(mode switch
            {
                SendChecksumMode.Crc16Modbus => "SendChecksum_Crc16Modbus",
                SendChecksumMode.Crc16Ccitt => "SendChecksum_Crc16Ccitt",
                SendChecksumMode.Crc16X25 => "SendChecksum_Crc16X25",
                SendChecksumMode.Sum8 => "SendChecksum_Sum8",
                SendChecksumMode.XorBcc => "SendChecksum_XorBcc",
                SendChecksumMode.Lrc => "SendChecksum_Lrc",
                _ => "SendChecksum_None",
            })
            : BindingOperations.DoNothing;

    /// <summary>不支持反向转换</summary>
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>发送附加结束符模式 → 本地化显示名</summary>
public sealed class SendTerminatorDisplayConverter : IValueConverter
{
    /// <summary>单例（XAML 静态引用）</summary>
    public static readonly SendTerminatorDisplayConverter Instance = new();

    /// <summary>枚举值转本地化文本</summary>
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is SendTerminatorMode mode
            ? LangStrings.Get(mode switch
            {
                SendTerminatorMode.Cr => "SendTerminator_Cr",
                SendTerminatorMode.Lf => "SendTerminator_Lf",
                SendTerminatorMode.Crlf => "SendTerminator_Crlf",
                _ => "SendTerminator_None",
            })
            : BindingOperations.DoNothing;

    /// <summary>不支持反向转换</summary>
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}