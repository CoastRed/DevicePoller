using DevicePoller.Core.Messaging;
using DevicePoller.Localization;
using DevicePoller.ViewModels.Base;

namespace DevicePoller.ViewModels.Socket;

/// <summary>网络调试日志条目（不可变展示数据）</summary>
public sealed class SocketLogEntry
{
    /// <summary>创建日志条目（isSystem 表示非收发的提示信息，isFromScript 表示脚本自动发出）</summary>
    public SocketLogEntry(DateTimeOffset time, bool isIncoming, string remote, string content, bool isSystem = false, bool useHex = false, bool isFromScript = false, string? directionOverride = null, TextEncodingKind textEncoding = TextEncodingKind.Utf8, byte[]? rawBytes = null, string? sourceName = null)
    {
        Time = time;
        IsIncoming = isIncoming;
        Remote = remote;
        Content = content;
        IsSystem = isSystem;
        UseHex = useHex;
        TextEncoding = textEncoding;
        RawBytes = rawBytes ?? [];
        IsFromScript = isFromScript;
        DirectionOverride = directionOverride;
        SourceName = sourceName;
    }

    /// <summary>记录时间</summary>
    public DateTimeOffset Time { get; }

    /// <summary>时间文本（年月日时分秒毫秒）</summary>
    public string TimeText => Time.ToString("yyyy-MM-dd HH:mm:ss.fff");

    /// <summary>是否接收方向（false 为发送）</summary>
    public bool IsIncoming { get; }

    /// <summary>是否为系统提示条目（连接失败、格式错误等）</summary>
    public bool IsSystem { get; }

    /// <summary>是否为脚本自动发出（定时发送/自动回复，展示专用样式与标签）</summary>
    public bool IsFromScript { get; }

    /// <summary>方向标签覆盖（脚本自动发出时区分自动回复/自动发送）</summary>
    public string? DirectionOverride { get; }

    /// <summary>产生该条目的脚本名称（自动回复条目，展示于方向标签后）</summary>
    public string? SourceName { get; }

    /// <summary>内容是否按十六进制展示（系统消息无模式）</summary>
    public bool UseHex { get; }

    /// <summary>文本模式下的字符编码</summary>
    public TextEncodingKind TextEncoding { get; }

    /// <summary>方向标签文字（随创建时语言，历史条目不刷新）；自动回复条目附带脚本名</summary>
    public string DirectionLabel => ScriptLogLabel.WithSource(IsSystem
        ? string.Empty
        : DirectionOverride ?? LangStrings.Get(IsIncoming ? "Socket_TagIncoming" : "Socket_TagOutgoing"), SourceName);

    /// <summary>方向符号（接收显示 ←，发送显示 →）</summary>
    public string DirectionText => IsIncoming ? "←" : "→";

    /// <summary>内容模式标签（十六进制/文本，系统消息为空）</summary>
    public string ModeLabel => IsSystem
        ? string.Empty
        : UseHex
            ? LangStrings.Get("Socket_TagHex")
            : TextEncoding switch
            {
                TextEncodingKind.Gbk => "GBK",
                TextEncodingKind.Ascii => "ASCII",
                _ => "UTF-8",
            };

    /// <summary>是否显示内容模式标签（系统消息无模式）</summary>
    public bool HasMode => !IsSystem;

    /// <summary>对端地址</summary>
    public string Remote { get; }

    /// <summary>内容文本（按会话编码显示）</summary>
    public string Content { get; }

    /// <summary>原始接收字节（仅底层接收条目携带，供二进制实时落盘使用）</summary>
    public byte[] RawBytes { get; }

    /// <summary>导出为单行文本日志（供实时落盘使用）</summary>
    public string FormatLogLine() => IsSystem
        ? $"[{TimeText}] {Content}"
        : $"[{TimeText}] {DirectionText} [{Remote}] [{ModeLabel}] {Content}";

    /// <summary>是否有对端地址（系统提示条目为 false）</summary>
    public bool HasRemote => !string.IsNullOrEmpty(Remote);
}
