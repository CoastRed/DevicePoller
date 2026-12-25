using DevicePoller.Core.Messaging;
using DevicePoller.ViewModels.Base;
using DevicePoller.ViewModels.Serial;
using DevicePoller.ViewModels.Socket;
using Xunit;

namespace DevicePoller.Core.Tests.ViewModels.Base;

/// <summary>脚本产生的日志条目在方向标签后附带脚本名</summary>
public sealed class ScriptLogLabelTests
{
    [Fact]
    public void 拼接_有脚本名时用间隔点连接()
    {
        Assert.Equal("自动回复 · 心跳", ScriptLogLabel.WithSource("自动回复", "心跳"));
    }

    [Fact]
    public void 拼接_无脚本名或标签为空时原样返回()
    {
        Assert.Equal("自动发送", ScriptLogLabel.WithSource("自动发送", null));
        Assert.Equal("自动发送", ScriptLogLabel.WithSource("自动发送", "  "));
        Assert.Equal(string.Empty, ScriptLogLabel.WithSource(string.Empty, "心跳"));
    }

    [Fact]
    public void 网络日志条目_自动回复附带脚本名_普通收发不带()
    {
        var autoReply = new SocketLogEntry(DateTimeOffset.Now, false, "127.0.0.1:8080", "收到", isFromScript: true, directionOverride: "自动回复", sourceName: "心跳");
        var plain = new SocketLogEntry(DateTimeOffset.Now, true, "127.0.0.1:8080", "hello");

        Assert.Equal("自动回复 · 心跳", autoReply.DirectionLabel);
        Assert.Equal(DevicePoller.Localization.LangStrings.Get("Socket_TagIncoming"), plain.DirectionLabel);
    }

    [Fact]
    public void 串口日志条目_自动回复附带脚本名_手动发送不带()
    {
        var autoReply = new SerialLogEntry(DateTimeOffset.Now, SerialLogDirection.Tx, [0x01], useHex: true, textEncoding: TextEncodingKind.Utf8, isFromScript: true, directionOverride: "自动回复", sourceName: "心跳");
        var manual = new SerialLogEntry(DateTimeOffset.Now, SerialLogDirection.Tx, [0x01], useHex: true, textEncoding: TextEncodingKind.Utf8, directionOverride: "TX");

        Assert.Equal("自动回复 · 心跳", autoReply.DirectionLabel);
        Assert.Contains("[自动回复 · 心跳]", autoReply.FormatExportLine());
        Assert.Equal("TX", manual.DirectionLabel);
    }
}