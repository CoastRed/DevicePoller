using System.Globalization;
using System.Text;

namespace DevicePoller.Core.Messaging;

/// <summary>回复片段类型（引用收到的组 / 固定内容）</summary>
public enum MessageReplySegmentKind
{
    /// <summary>引用收到的第 N 组（单字节）</summary>
    Reference,

    /// <summary>固定十六进制内容</summary>
    Literal,
}

/// <summary>回复片段（持久化时序列化为 {n} 或字面量，拼回内容模板）</summary>
public sealed record MessageReplySegment(MessageReplySegmentKind Kind, int GroupIndex, string Literal);

/// <summary>十六进制回复模板：{n} 占位符替换为收到的第 n 字节；模板与片段列表可互转</summary>
public static class MessageReplyTemplate
{
    /// <summary>渲染模板；占位符越界、语法非法或结果非法十六进制时失败</summary>
    public static bool TryRender(string template, byte[] received, out byte[] rendered)
    {
        rendered = [];
        var builder = new StringBuilder(template.Length);
        var index = 0;
        while (index < template.Length)
        {
            var ch = template[index];
            if (ch == '{')
            {
                var close = template.IndexOf('}', index + 1);
                if (close < 0
                    || !int.TryParse(template[(index + 1)..close], NumberStyles.Integer, CultureInfo.InvariantCulture, out var group)
                    || group < 1
                    || group > received.Length)
                {
                    return false;
                }

                builder.Append(Convert.ToHexString(received, group - 1, 1));
                index = close + 1;
            }
            else if (ch == '}')
            {
                // 不允许出现孤立的右花括号
                return false;
            }
            else
            {
                builder.Append(ch);
                index++;
            }
        }

        return MessageDataEncoder.TryParseHex(builder.ToString(), out rendered);
    }

    /// <summary>把模板解析为片段列表（无法识别的占位符按字面量保留，空模板返回空列表）</summary>
    public static IReadOnlyList<MessageReplySegment> ParseSegments(string? template)
    {
        var segments = new List<MessageReplySegment>();
        var literal = new StringBuilder();
        var text = template ?? string.Empty;
        var index = 0;
        while (index < text.Length)
        {
            if (text[index] == '{')
            {
                var close = text.IndexOf('}', index + 1);
                if (close > index + 1
                    && int.TryParse(text[(index + 1)..close], NumberStyles.Integer, CultureInfo.InvariantCulture, out var group))
                {
                    FlushLiteral(segments, literal);
                    segments.Add(new MessageReplySegment(MessageReplySegmentKind.Reference, group, string.Empty));
                    index = close + 1;
                    continue;
                }
            }

            literal.Append(text[index]);
            index++;
        }

        FlushLiteral(segments, literal);
        return segments;
    }

    /// <summary>把片段列表序列化为模板（引用输出 {n}，字面量原样，空片段跳过）</summary>
    public static string FormatSegments(IEnumerable<MessageReplySegment> segments)
        => string.Join(" ", segments
            .Select(segment => segment.Kind == MessageReplySegmentKind.Reference
                ? $"{{{segment.GroupIndex.ToString(CultureInfo.InvariantCulture)}}}"
                : segment.Literal.Trim())
            .Where(part => part.Length > 0));

    /// <summary>把累积的字面量写入片段列表（去首尾空白，空内容跳过）</summary>
    private static void FlushLiteral(List<MessageReplySegment> segments, StringBuilder literal)
    {
        var value = literal.ToString().Trim();
        literal.Clear();
        if (value.Length > 0)
        {
            segments.Add(new MessageReplySegment(MessageReplySegmentKind.Literal, 0, value));
        }
    }
}