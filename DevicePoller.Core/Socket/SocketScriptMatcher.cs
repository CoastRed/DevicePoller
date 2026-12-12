using System.Text;

namespace DevicePoller.Core.Socket;

/// <summary>自动回复匹配器（按会话编码模式规范化后比较）</summary>
public static class SocketScriptMatcher
{
    /// <summary>把接收数据规范化为匹配文本（HEX 为大写无空格字符串，文本为 UTF-8 解码）</summary>
    public static string Normalize(byte[] data, bool useHex)
        => useHex ? Convert.ToHexString(data) : Encoding.UTF8.GetString(data);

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
    public static bool Matches(byte[] data, bool useHex, SocketMatchType matchType, string pattern)
    {
        var normalizedData = Normalize(data, useHex);
        var normalizedPattern = NormalizePattern(pattern, useHex);
        if (normalizedPattern.Length == 0)
        {
            return false;
        }

        return matchType switch
        {
            SocketMatchType.Prefix => normalizedData.StartsWith(normalizedPattern, StringComparison.Ordinal),
            SocketMatchType.Full => normalizedData.Equals(normalizedPattern, StringComparison.Ordinal),
            _ => normalizedData.Contains(normalizedPattern, StringComparison.Ordinal),
        };
    }
}