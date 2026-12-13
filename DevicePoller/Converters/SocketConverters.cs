using System.Globalization;
using Avalonia.Data;
using Avalonia.Data.Converters;
using DevicePoller.Core.Messaging;
using DevicePoller.Core.Socket;
using DevicePoller.Localization;

namespace DevicePoller.Converters;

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
/// <summary>脚本类型 → 本地化显示名</summary>
public sealed class SocketScriptTypeDisplayConverter : IValueConverter
{
    /// <summary>单例（XAML 静态引用）</summary>
    public static readonly SocketScriptTypeDisplayConverter Instance = new();

    /// <summary>枚举值转本地化文本</summary>
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is DebugScriptType type
            ? LangStrings.Get(type switch
            {
                DebugScriptType.Timed => "Script_TypeTimed",
                DebugScriptType.AutoReply => "Script_TypeAutoReply",
                _ => "Script_TypeManual",
            })
            : BindingOperations.DoNothing;

    /// <summary>不支持反向转换</summary>
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>匹配规则类型 → 本地化显示名</summary>
public sealed class SocketMatchTypeDisplayConverter : IValueConverter
{
    /// <summary>单例（XAML 静态引用）</summary>
    public static readonly SocketMatchTypeDisplayConverter Instance = new();

    /// <summary>枚举值转本地化文本</summary>
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is DebugMatchType type
            ? LangStrings.Get(type switch
            {
                DebugMatchType.Full => "Script_MatchFull",
                DebugMatchType.Contains => "Script_MatchContains",
                _ => "Script_MatchPrefix",
            })
            : BindingOperations.DoNothing;

    /// <summary>不支持反向转换</summary>
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
/// <summary>脚本数量 → 列表是否为空（0 时显示空态提示）</summary>
public sealed class SocketScriptCountToIsEmptyConverter : IValueConverter
{
    /// <summary>单例（XAML 静态引用）</summary>
    public static readonly SocketScriptCountToIsEmptyConverter Instance = new();

    /// <summary>数量为 0 返回 true</summary>
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is int count && count == 0;

    /// <summary>不支持反向转换</summary>
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
/// <summary>枚举值 → 是否等于参数字符串（抽屉页签互斥显隐，便于扩展新页签）</summary>
public sealed class EnumEqualsToBoolConverter : IValueConverter
{
    /// <summary>单例（XAML 静态引用）</summary>
    public static readonly EnumEqualsToBoolConverter Instance = new();

    /// <summary>枚举值字符串与参数一致返回 true</summary>
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value?.ToString() == parameter?.ToString();

    /// <summary>不支持反向转换</summary>
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
/// <summary>枚举值 → 是否不等于参数字符串（隐藏“无校验/无结束符”占位）</summary>
public sealed class EnumNotEqualsToBoolConverter : IValueConverter
{
    /// <summary>单例（XAML 静态引用）</summary>
    public static readonly EnumNotEqualsToBoolConverter Instance = new();

    /// <summary>枚举值字符串与参数不一致返回 true</summary>
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value?.ToString() != parameter?.ToString();

    /// <summary>不支持反向转换</summary>
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
/// <summary>回复片段类型 → 本地化显示名</summary>
public sealed class SocketReplySegmentKindDisplayConverter : IValueConverter
{
    /// <summary>单例（XAML 静态引用）</summary>
    public static readonly SocketReplySegmentKindDisplayConverter Instance = new();

    /// <summary>枚举值转本地化文本</summary>
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is MessageReplySegmentKind kind
            ? LangStrings.Get(kind == MessageReplySegmentKind.Reference
                ? "Script_SegmentReference"
                : "Script_SegmentLiteral")
            : BindingOperations.DoNothing;

    /// <summary>不支持反向转换</summary>
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
