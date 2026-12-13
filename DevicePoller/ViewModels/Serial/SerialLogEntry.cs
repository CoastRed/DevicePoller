using CommunityToolkit.Mvvm.ComponentModel;
using DevicePoller.Core.Messaging;
using DevicePoller.Localization;

namespace DevicePoller.ViewModels.Serial;

/// <summary>串口日志记录方向</summary>
public enum SerialLogDirection
{
    /// <summary>发送数据</summary>
    Tx,

    /// <summary>接收数据</summary>
    Rx,

    /// <summary>系统状态或提示事件</summary>
    System,
}

/// <summary>串口日志方向过滤选项</summary>
public enum SerialLogDirectionFilter
{
    /// <summary>全部记录</summary>
    All,

    /// <summary>仅看接收</summary>
    RxOnly,

    /// <summary>仅看发送</summary>
    TxOnly,
}

/// <summary>串口调试日志单条记录（保留原始字节副本，切换 HEX/GBK/UTF-8 时可实时重渲染）</summary>
public sealed partial class SerialLogEntry : ObservableObject
{
    #region 字段与构造

    private readonly string? _directionOverride;

    public SerialLogEntry(
        DateTimeOffset timestamp,
        SerialLogDirection direction,
        byte[] rawBytes,
        bool useHex,
        TextEncodingKind textEncoding,
        string? systemMessage = null,
        bool isFromScript = false,
        string? directionOverride = null)
    {
        Timestamp = timestamp;
        Direction = direction;
        RawBytes = rawBytes;
        SystemMessage = systemMessage ?? string.Empty;
        IsFromScript = isFromScript;
        _directionOverride = directionOverride;
        UseHex = useHex;
        TextEncoding = textEncoding;
        Content = BuildContent(useHex, textEncoding);
    }

    #endregion

    #region 属性

    /// <summary>记录时间戳</summary>
    public DateTimeOffset Timestamp { get; }

    /// <summary>格式化时间戳文本（精确到毫秒）</summary>
    public string TimestampText => Timestamp.ToLocalTime().ToString("HH:mm:ss.fff");

    /// <summary>日志方向</summary>
    public SerialLogDirection Direction { get; }

    /// <summary>原始字节数据（系统消息为空数组）</summary>
    public byte[] RawBytes { get; }

    /// <summary>系统消息原文</summary>
    public string SystemMessage { get; }

    /// <summary>是否为脚本触发发送</summary>
    public bool IsFromScript { get; }

    /// <summary>是否为接收数据</summary>
    public bool IsIncoming => Direction == SerialLogDirection.Rx;

    /// <summary>是否为发送数据</summary>
    public bool IsOutgoing => Direction == SerialLogDirection.Tx;

    /// <summary>是否为系统提示</summary>
    public bool IsSystem => Direction == SerialLogDirection.System;

    /// <summary>字节长度</summary>
    public int ByteCount => RawBytes.Length;

    /// <summary>字节长度显示文本</summary>
    public string ByteCountText => IsSystem ? string.Empty : $"{ByteCount} B";

    /// <summary>是否显示编码与字节元信息（系统事件不显示）</summary>
    public bool HasModeTag => !IsSystem;

    /// <summary>方向显示标签</summary>
    public string DirectionLabel => !string.IsNullOrEmpty(_directionOverride)
        ? _directionOverride
        : Direction switch
        {
            SerialLogDirection.Rx => "RX",
            SerialLogDirection.Tx => "TX",
            _ => "SYS",
        };

    /// <summary>当前展示是否使用十六进制</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ModeTag))]
    public partial bool UseHex { get; set; }

    /// <summary>当前展示字符编码</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ModeTag))]
    public partial TextEncodingKind TextEncoding { get; set; }

    /// <summary>格式化后的展示文本</summary>
    [ObservableProperty]
    public partial string Content { get; set; }

    /// <summary>编码标签（如 HEX / UTF-8 / GBK / ASCII）</summary>
    public string ModeTag => IsSystem
        ? string.Empty
        : UseHex
            ? LangStrings.Get("Socket_TagHex")
            : TextEncoding switch
            {
                TextEncodingKind.Gbk => "GBK",
                TextEncodingKind.Ascii => "ASCII",
                _ => "UTF-8",
            };

    #endregion

    #region 格式化与导出

    /// <summary>切换全局展示编码后刷新本条展示文本（系统消息与固定脚本模式保持安全渲染）</summary>
    public void RefreshFormat(bool useHex, TextEncodingKind textEncoding)
    {
        if (IsSystem)
        {
            return;
        }

        UseHex = useHex;
        TextEncoding = textEncoding;
        Content = BuildContent(useHex, textEncoding);
    }

    /// <summary>导出为单行文本日志</summary>
    public string FormatExportLine() => IsSystem
        ? $"[{TimestampText}] [{DirectionLabel}] {Content}"
        : $"[{TimestampText}] [{DirectionLabel}] [{ModeTag}] ({ByteCount}B) {Content}";

    private string BuildContent(bool useHex, TextEncodingKind textEncoding)
        => IsSystem ? SystemMessage : MessageDataEncoder.ToDisplayText(RawBytes, useHex, textEncoding);

    #endregion
}