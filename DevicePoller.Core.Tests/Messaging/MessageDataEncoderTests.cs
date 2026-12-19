using DevicePoller.Core.Messaging;
using Xunit;

namespace DevicePoller.Core.Tests.Messaging;

public sealed class MessageDataEncoderTests
{

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void 文本模式解析_Null或空文本视为无内容(string? text)
    {
        // 输入框清空时绑定可能回写 null，解析不能抛异常
        Assert.True(MessageDataEncoder.TryParse(text, false, TextEncodingKind.Utf8, out var data));
        Assert.Empty(data);
    }
    [Fact]
    public void TryParse_十六进制支持分隔符与0x前缀()
    {
        Assert.True(MessageDataEncoder.TryParse("A1 B2 03", true, out var spaced));
        Assert.Equal([0xA1, 0xB2, 0x03], spaced);

        Assert.True(MessageDataEncoder.TryParse("0xA1,0xB2;0x03", true, out var prefixed));
        Assert.Equal([0xA1, 0xB2, 0x03], prefixed);

        Assert.True(MessageDataEncoder.TryParse("a1b203", true, out var compact));
        Assert.Equal([0xA1, 0xB2, 0x03], compact);
    }

    [Fact]
    public void TryParse_十六进制长度为奇数或含非法字符时解析失败()
    {
        Assert.False(MessageDataEncoder.TryParse("A1 B2 3", true, out _));
        Assert.False(MessageDataEncoder.TryParse("G1", true, out _));
        Assert.Empty(Array.Empty<byte>());
    }

    [Fact]
    public void TryParse_ASCII模式按UTF8编码()
    {
        Assert.True(MessageDataEncoder.TryParse("AB", false, out var data));
        Assert.Equal([0x41, 0x42], data);
    }

    [Fact]
    public void ToDisplayText_十六进制两位一组以空格分隔()
    {
        var text = MessageDataEncoder.ToDisplayText([0x0A, 0xFF, 0x01], true);
        Assert.Equal("0A FF 01", text);
        Assert.Equal(string.Empty, MessageDataEncoder.ToDisplayText([], true));
    }

    [Fact]
    public void ToDisplayText_ASCII模式按UTF8解码()
    {
        Assert.Equal("AB", MessageDataEncoder.ToDisplayText([0x41, 0x42], false));
    }

    [Fact]
    public void TryParse与ToDisplayText_GBK中文编解码往返正确()
    {
        Assert.True(MessageDataEncoder.TryParse("温度25.6℃", false, TextEncodingKind.Gbk, out var gbkBytes));
        // "温度" 的 GBK 编码为 CE C2 B6 C8
        Assert.Equal([0xCE, 0xC2, 0xB6, 0xC8], gbkBytes[..4]);
        Assert.Equal("温度25.6℃", MessageDataEncoder.ToDisplayText(gbkBytes, false, TextEncodingKind.Gbk));
    }

    [Fact]
    public void ToDisplayText_GBK与UTF8遇到残缺非法字节安全替换不抛异常()
    {
        byte[] truncated = [0xCE, 0xFF, 0xFE];
        var gbkText = MessageDataEncoder.ToDisplayText(truncated, false, TextEncodingKind.Gbk);
        var utf8Text = MessageDataEncoder.ToDisplayText(truncated, false, TextEncodingKind.Utf8);
        var asciiText = MessageDataEncoder.ToDisplayText([0x41, 0x42], false, TextEncodingKind.Ascii);

        Assert.NotEmpty(gbkText);
        Assert.NotEmpty(utf8Text);
        Assert.Equal("AB", asciiText);
    }

    [Fact]
    public void MessageScriptMatcher_GBK模式匹配中文关键字命中()
    {
        Assert.True(MessageDataEncoder.TryParse("状态:正常", false, TextEncodingKind.Gbk, out var payload));

        Assert.True(MessageScriptMatcher.Matches(payload, false, DebugMatchType.Contains, "正常", TextEncodingKind.Gbk));
        Assert.True(MessageScriptMatcher.Matches(payload, false, DebugMatchType.Prefix, "状态:", TextEncodingKind.Gbk));
        Assert.False(MessageScriptMatcher.Matches(payload, false, DebugMatchType.Contains, "正常", TextEncodingKind.Utf8));
    }

    [Fact]
    public void SendSuffixBuilder_GBK模式拼接自定义中文尾串()
    {
        Assert.True(MessageDataEncoder.TryParse("温度", false, TextEncodingKind.Gbk, out var body));
        Assert.True(SendSuffixBuilder.TryBuild(
            body,
            SendChecksumMode.None,
            SendTerminatorMode.None,
            "正常",
            useHex: false,
            TextEncodingKind.Gbk,
            out var built,
            out var errorKey));

        Assert.Equal(string.Empty, errorKey);
        Assert.Equal("温度正常", MessageDataEncoder.ToDisplayText(built, false, TextEncodingKind.Gbk));
    }

    [Fact]
    public void FormatHexText_清洗分隔符并每两位加空格()
    {
        Assert.Equal("01 02 03", MessageDataEncoder.FormatHexText("010203"));
        Assert.Equal("01 02 03", MessageDataEncoder.FormatHexText("01,02;03"));
        Assert.Equal("01 02 03", MessageDataEncoder.FormatHexText("0x010x020x03"));
        Assert.Equal("AB CD", MessageDataEncoder.FormatHexText("abcd"));
        Assert.Equal("01 0", MessageDataEncoder.FormatHexText("010"));
        Assert.Equal(string.Empty, MessageDataEncoder.FormatHexText("  "));
        Assert.Equal(string.Empty, MessageDataEncoder.FormatHexText(null));
    }
}