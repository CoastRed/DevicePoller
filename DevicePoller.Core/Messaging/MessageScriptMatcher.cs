using System.Globalization;
using System.Text;

namespace DevicePoller.Core.Messaging;

/// <summary>分组匹配规则（1 基组索引 = 单字节期望值）</summary>
public sealed record MessageGroupRule(int Index, byte Value);

/// <summary>自动回复匹配器（按会话编码模式与字符集规范化后比较）</summary>
public static class MessageScriptMatcher
{
    /// <summary>把接收数据规范化为匹配文本（HEX 为大写无空格字符串，文本按指定字符集解码）</summary>
    public static string Normalize(byte[] data, bool useHex, TextEncodingKind encodingKind = TextEncodingKind.Utf8)
        => useHex ? Convert.ToHexString(data) : MessageDataEncoder.GetEncoding(encodingKind).GetString(data);

    /// <summary>把规则内容规范化为匹配文本（HEX 去分隔符转大写，文本原样）</summary>
    public static string NormalizePattern(string pattern, bool useHex)
    {
        if (!useHex)
        {
            return pattern;
        }

        var builder = new StringBuilder(pattern.Length);
        foreach (var ch in pattern)
        {
            if (!char.IsWhiteSpace(ch) && ch is not ',' and not ';')
            {
                builder.Append(char.ToUpperInvariant(ch));
            }
        }

        // 去掉 0x 前缀，与发送输入解析规则一致
        return builder.ToString().Replace("0X", string.Empty, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>按规则类型判断规范化后的数据是否命中</summary>
    public static bool Matches(
        byte[] data,
        bool useHex,
        DebugMatchType matchType,
        string pattern,
        TextEncodingKind encodingKind = TextEncodingKind.Utf8)
    {
        var normalizedData = Normalize(data, useHex, encodingKind);
        var normalizedPattern = NormalizePattern(pattern, useHex);
        if (normalizedPattern.Length == 0)
        {
            return false;
        }

        return matchType switch
        {
            DebugMatchType.Prefix => normalizedData.StartsWith(normalizedPattern, StringComparison.Ordinal),
            DebugMatchType.Full => normalizedData.Equals(normalizedPattern, StringComparison.Ordinal),
            _ => normalizedData.Contains(normalizedPattern, StringComparison.Ordinal),
        };
    }

    /// <summary>解析分组匹配规则（语法如 "1=01, 3=03"，支持逗号/分号/空格分隔）；格式非法返回 false，空规则视为未配置</summary>
    public static bool TryParseGroupRules(string? rules, out IReadOnlyList<MessageGroupRule> parsed)
    {
        parsed = [];
        if (string.IsNullOrWhiteSpace(rules))
        {
            return true;
        }

        var result = new List<MessageGroupRule>();
        foreach (var part in rules.Split([' ', '\t', ',', ';'], StringSplitOptions.RemoveEmptyEntries))
        {
            var pair = part.Split('=');
            if (pair.Length != 2
                || !int.TryParse(pair[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var group)
                || group < 1
                || !MessageDataEncoder.TryParseHex(pair[1], out var value)
                || value.Length != 1)
            {
                return false;
            }

            result.Add(new MessageGroupRule(group, value[0]));
        }

        parsed = result;
        return true;
    }

    /// <summary>分组匹配：全部规则命中才通过（组索引越界视为不匹配）</summary>
    public static bool MatchesGroups(byte[] data, IReadOnlyList<MessageGroupRule> rules)
        => rules.All(rule => rule.Index <= data.Length && data[rule.Index - 1] == rule.Value);

    /// <summary>长度匹配：收到的字节数与期望值精确相等（期望值非法视为不匹配）</summary>
    public static bool MatchesLength(byte[] data, int expectedLength)
        => expectedLength > 0 && data.Length == expectedLength;
}