using DevicePoller.Core.Socket;
using Xunit;

namespace DevicePoller.Core.Tests.Socket;

public sealed class SocketScriptMatcherTests
{
    [Fact]
    public void Hex规范化_大写无空格()
    {
        var data = new byte[] { 0x01, 0x03, 0x00, 0x00 };

        var normalized = SocketScriptMatcher.Normalize(data, useHex: true);

        Assert.Equal("01030000", normalized);
    }

    [Fact]
    public void Hex规则_前缀匹配忽略分隔符与大小写()
    {
        var data = new byte[] { 0x01, 0x03, 0x00, 0x00, 0x0A };

        Assert.True(SocketScriptMatcher.Matches(data, useHex: true, SocketMatchType.Prefix, "0103"));
        Assert.True(SocketScriptMatcher.Matches(data, useHex: true, SocketMatchType.Prefix, "01 03"));
        Assert.True(SocketScriptMatcher.Matches(data, useHex: true, SocketMatchType.Prefix, "0x0103"));
        Assert.False(SocketScriptMatcher.Matches(data, useHex: true, SocketMatchType.Prefix, "0104"));
    }

    [Fact]
    public void Hex规则_完整匹配()
    {
        var data = new byte[] { 0x01, 0x02 };

        Assert.True(SocketScriptMatcher.Matches(data, useHex: true, SocketMatchType.Full, "0102"));
        Assert.False(SocketScriptMatcher.Matches(data, useHex: true, SocketMatchType.Full, "01"));
    }

    [Fact]
    public void Hex规则_包含匹配()
    {
        var data = new byte[] { 0xAA, 0x55, 0x01, 0x02 };

        Assert.True(SocketScriptMatcher.Matches(data, useHex: true, SocketMatchType.Contains, "55 01"));
        Assert.False(SocketScriptMatcher.Matches(data, useHex: true, SocketMatchType.Contains, "03"));
    }

    [Fact]
    public void 文本规则_按解码文本匹配且大小写敏感()
    {
        var data = "Motor ON"u8.ToArray();

        Assert.True(SocketScriptMatcher.Matches(data, useHex: false, SocketMatchType.Prefix, "Motor"));
        Assert.False(SocketScriptMatcher.Matches(data, useHex: false, SocketMatchType.Prefix, "motor"));
        Assert.True(SocketScriptMatcher.Matches(data, useHex: false, SocketMatchType.Contains, "ON"));
    }

    [Fact]
    public void 空规则永不命中()
    {
        var data = new byte[] { 0x01 };

        Assert.False(SocketScriptMatcher.Matches(data, useHex: true, SocketMatchType.Prefix, "  "));
        Assert.False(SocketScriptMatcher.Matches(data, useHex: false, SocketMatchType.Contains, string.Empty));
    }
}