using DevicePoller.Core.Messaging;
using Xunit;

namespace DevicePoller.Core.Tests.Messaging;

public sealed class MessageScriptMatcherTests
{
    [Fact]
    public void Hex规范化_大写无空格()
    {
        var data = new byte[] { 0x01, 0x03, 0x00, 0x00 };

        var normalized = MessageScriptMatcher.Normalize(data, useHex: true);

        Assert.Equal("01030000", normalized);
    }

    [Fact]
    public void Hex规则_前缀匹配忽略分隔符与大小写()
    {
        var data = new byte[] { 0x01, 0x03, 0x00, 0x00, 0x0A };

        Assert.True(MessageScriptMatcher.Matches(data, useHex: true, DebugMatchType.Prefix, "0103"));
        Assert.True(MessageScriptMatcher.Matches(data, useHex: true, DebugMatchType.Prefix, "01 03"));
        Assert.True(MessageScriptMatcher.Matches(data, useHex: true, DebugMatchType.Prefix, "0x0103"));
        Assert.False(MessageScriptMatcher.Matches(data, useHex: true, DebugMatchType.Prefix, "0104"));
    }

    [Fact]
    public void Hex规则_完整匹配()
    {
        var data = new byte[] { 0x01, 0x02 };

        Assert.True(MessageScriptMatcher.Matches(data, useHex: true, DebugMatchType.Full, "0102"));
        Assert.False(MessageScriptMatcher.Matches(data, useHex: true, DebugMatchType.Full, "01"));
    }

    [Fact]
    public void Hex规则_包含匹配()
    {
        var data = new byte[] { 0xAA, 0x55, 0x01, 0x02 };

        Assert.True(MessageScriptMatcher.Matches(data, useHex: true, DebugMatchType.Contains, "55 01"));
        Assert.False(MessageScriptMatcher.Matches(data, useHex: true, DebugMatchType.Contains, "03"));
    }

    [Fact]
    public void 文本规则_按解码文本匹配且大小写敏感()
    {
        var data = "Motor ON"u8.ToArray();

        Assert.True(MessageScriptMatcher.Matches(data, useHex: false, DebugMatchType.Prefix, "Motor"));
        Assert.False(MessageScriptMatcher.Matches(data, useHex: false, DebugMatchType.Prefix, "motor"));
        Assert.True(MessageScriptMatcher.Matches(data, useHex: false, DebugMatchType.Contains, "ON"));
    }

    [Fact]
    public void 空规则永不命中()
    {
        var data = new byte[] { 0x01 };

        Assert.False(MessageScriptMatcher.Matches(data, useHex: true, DebugMatchType.Prefix, "  "));
        Assert.False(MessageScriptMatcher.Matches(data, useHex: false, DebugMatchType.Contains, string.Empty));
    }


    [Fact]

    public void 分组规则解析_合法与非法()

    {

        Assert.True(MessageScriptMatcher.TryParseGroupRules("1=01, 3=03", out var rules));

        Assert.Equal(2, rules.Count);

        Assert.Equal(1, rules[0].Index);

        Assert.Equal((byte)0x01, rules[0].Value);

        Assert.Equal((byte)0x03, rules[1].Value);



        Assert.True(MessageScriptMatcher.TryParseGroupRules("  ", out var empty));

        Assert.Empty(empty);



        Assert.False(MessageScriptMatcher.TryParseGroupRules("a=01", out _));

        Assert.False(MessageScriptMatcher.TryParseGroupRules("1=GG", out _));

        Assert.False(MessageScriptMatcher.TryParseGroupRules("1=0102", out _));

        Assert.False(MessageScriptMatcher.TryParseGroupRules("0=01", out _));

        Assert.False(MessageScriptMatcher.TryParseGroupRules("1", out _));

    }



    [Fact]

    public void 分组匹配_命中与越界()

    {

        var data = new byte[] { 0x01, 0x02, 0x03, 0x04 };

        Assert.True(MessageScriptMatcher.TryParseGroupRules("1=01, 3=03", out var hit));

        Assert.True(MessageScriptMatcher.MatchesGroups(data, hit));



        Assert.True(MessageScriptMatcher.TryParseGroupRules("1=02", out var missValue));

        Assert.False(MessageScriptMatcher.MatchesGroups(data, missValue));



        Assert.True(MessageScriptMatcher.TryParseGroupRules("5=01", out var outOfRange));

        Assert.False(MessageScriptMatcher.MatchesGroups(data, outOfRange));

    }



    [Fact]

    public void 分组与长度_组合全部命中()

    {

        var data = new byte[] { 0x01, 0x02, 0x03, 0x04 };

        Assert.True(MessageScriptMatcher.MatchesLength(data, 4));

        Assert.False(MessageScriptMatcher.MatchesLength(data, 3));

        Assert.False(MessageScriptMatcher.MatchesLength(data, 0));



        Assert.True(MessageScriptMatcher.TryParseGroupRules("2=02", out var groups));

        Assert.True(MessageScriptMatcher.MatchesGroups(data, groups) && MessageScriptMatcher.MatchesLength(data, 4));



        Assert.True(MessageScriptMatcher.TryParseGroupRules("4=99", out var groupsMiss));

        Assert.False(MessageScriptMatcher.MatchesGroups(data, groupsMiss) && MessageScriptMatcher.MatchesLength(data, 4));

    }
}
