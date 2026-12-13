namespace DevicePoller.Core.Messaging;

/// <summary>文本收发字符编码类型（Socket 与串口共享）</summary>
public enum TextEncodingKind
{
    /// <summary>UTF-8 编码（默认）</summary>
    Utf8,

    /// <summary>ASCII 编码</summary>
    Ascii,

    /// <summary>GBK 中文编码（代码页 936）</summary>
    Gbk,
}