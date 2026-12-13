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


    [Fact]

    public void 分组规则解析_合法与非法()

    {

        Assert.True(SocketScriptMatcher.TryParseGroupRules("1=01, 3=03", out var rules));

        Assert.Equal(2, rules.Count);

        Assert.Equal(1, rules[0].Index);

        Assert.Equal((byte)0x01, rules[0].Value);

        Assert.Equal((byte)0x03, rules[1].Value);



        Assert.True(SocketScriptMatcher.TryParseGroupRules("  ", out var empty));

        Assert.Empty(empty);



        Assert.False(SocketScriptMatcher.TryParseGroupRules("a=01", out _));

        Assert.False(SocketScriptMatcher.TryParseGroupRules("1=GG", out _));

        Assert.False(SocketScriptMatcher.TryParseGroupRules("1=0102", out _));

        Assert.False(SocketScriptMatcher.TryParseGroupRules("0=01", out _));

        Assert.False(SocketScriptMatcher.TryParseGroupRules("1", out _));

    }



    [Fact]

    public void 分组匹配_命中与越界()

    {

        var data = new byte[] { 0x01, 0x02, 0x03, 0x04 };

        Assert.True(SocketScriptMatcher.TryParseGroupRules("1=01, 3=03", out var hit));

        Assert.True(SocketScriptMatcher.MatchesGroups(data, hit));



        Assert.True(SocketScriptMatcher.TryParseGroupRules("1=02", out var missValue));

        Assert.False(SocketScriptMatcher.MatchesGroups(data, missValue));



        Assert.True(SocketScriptMatcher.TryParseGroupRules("5=01", out var outOfRange));

        Assert.False(SocketScriptMatcher.MatchesGroups(data, outOfRange));

    }



    [Fact]

    public void 分组与长度_组合全部命中()

    {

        var data = new byte[] { 0x01, 0x02, 0x03, 0x04 };

        Assert.True(SocketScriptMatcher.MatchesLength(data, 4));

        Assert.False(SocketScriptMatcher.MatchesLength(data, 3));

        Assert.False(SocketScriptMatcher.MatchesLength(data, 0));



        Assert.True(SocketScriptMatcher.TryParseGroupRules("2=02", out var groups));

        Assert.True(SocketScriptMatcher.MatchesGroups(data, groups) && SocketScriptMatcher.MatchesLength(data, 4));



        Assert.True(SocketScriptMatcher.TryParseGroupRules("4=99", out var groupsMiss));

        Assert.False(SocketScriptMatcher.MatchesGroups(data, groupsMiss) && SocketScriptMatcher.MatchesLength(data, 4));

    }
}
