using System.Globalization;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Media;
using DevicePoller.Core.Messaging;
using DevicePoller.Core.Serial;
using DevicePoller.Localization;
using DevicePoller.ViewModels.Serial;

namespace DevicePoller.Converters;

/// <summary>串口校验位 → 本地化显示名</summary>
public sealed class SerialParityDisplayConverter : IValueConverter
{
    public static readonly SerialParityDisplayConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is SerialPortParity parity
            ? LangStrings.Get(parity switch
            {
                SerialPortParity.Odd => "Serial_ParityOdd",
                SerialPortParity.Even => "Serial_ParityEven",
                SerialPortParity.Mark => "Serial_ParityMark",
                SerialPortParity.Space => "Serial_ParitySpace",
                _ => "Serial_ParityNone",
            })
            : BindingOperations.DoNothing;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>串口停止位 → 本地化显示名</summary>
public sealed class SerialStopBitsDisplayConverter : IValueConverter
{
    public static readonly SerialStopBitsDisplayConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is SerialPortStopBits stopBits
            ? LangStrings.Get(stopBits switch
            {
                SerialPortStopBits.OnePointFive => "Serial_StopOnePointFive",
                SerialPortStopBits.Two => "Serial_StopTwo",
                _ => "Serial_StopOne",
            })
            : BindingOperations.DoNothing;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>串口流控 → 本地化显示名</summary>
public sealed class SerialHandshakeDisplayConverter : IValueConverter
{
    public static readonly SerialHandshakeDisplayConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is SerialHandshake handshake
            ? LangStrings.Get(handshake switch
            {
                SerialHandshake.RequestToSend => "Serial_HandshakeRtsCts",
                SerialHandshake.XOnXOff => "Serial_HandshakeXOnXOff",
                SerialHandshake.RequestToSendXOnXOff => "Serial_HandshakeBoth",
                _ => "Serial_HandshakeNone",
            })
            : BindingOperations.DoNothing;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>分帧模式 → 本地化显示名</summary>
public sealed class SerialFrameModeDisplayConverter : IValueConverter
{
    public static readonly SerialFrameModeDisplayConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is SerialFrameMode mode
            ? LangStrings.Get(mode switch
            {
                SerialFrameMode.LineBreak => "Serial_FrameLineBreak",
                SerialFrameMode.Raw => "Serial_FrameRaw",
                _ => "Serial_FrameTimeout",
            })
            : BindingOperations.DoNothing;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>文本编码 → 本地化显示名</summary>
public sealed class TextEncodingDisplayConverter : IValueConverter
{
    public static readonly TextEncodingDisplayConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is TextEncodingKind encoding
            ? LangStrings.Get(encoding switch
            {
                TextEncodingKind.Gbk => "Serial_EncodingGbk",
                TextEncodingKind.Ascii => "Serial_EncodingAscii",
                _ => "Serial_EncodingUtf8",
            })
            : BindingOperations.DoNothing;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>串口日志方向过滤 → 本地化显示名</summary>
public sealed class SerialDirectionFilterDisplayConverter : IValueConverter
{
    public static readonly SerialDirectionFilterDisplayConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is SerialLogDirectionFilter filter
            ? LangStrings.Get(filter switch
            {
                SerialLogDirectionFilter.RxOnly => "Serial_FilterRx",
                SerialLogDirectionFilter.TxOnly => "Serial_FilterTx",
                _ => "Serial_FilterAll",
            })
            : BindingOperations.DoNothing;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>硬件引脚高/低电平 → 指示灯画刷</summary>
public sealed class PinStateToBrushConverter : IValueConverter
{
    public static readonly PinStateToBrushConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is true ? Brushes.MediumSeaGreen : Brushes.Gray;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}