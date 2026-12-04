using System.Text;

namespace DevicePoller.Core.Socket;

/// <summary>网络调试收发内容编码器（十六进制与 ASCII 文本互转）</summary>
public static class SocketDataEncoder
{
    /// <summary>按编码模式把输入文本解析为字节数组</summary>
    public static bool TryParse(string text, bool useHex, out byte[] data)
    {
        if (useHex)
        {
            return TryParseHex(text, out data);
        }

        data = Encoding.UTF8.GetBytes(text);
        return true;
    }

    /// <summary>按编码模式把字节数组转换为显示文本</summary>
    public static string ToDisplayText(byte[] data, bool useHex)
        => useHex ? ToHexText(data) : Encoding.UTF8.GetString(data);

    /// <summary>字节数组转十六进制文本（大写、两位一组以空格分隔）</summary>
    public static string ToHexText(byte[] data)
    {
        if (data.Length == 0)
        {
            return string.Empty;
        }

        var hex = Convert.ToHexString(data);
        var builder = new StringBuilder(hex.Length + hex.Length / 2);
        for (var i = 0; i < hex.Length; i += 2)
        {
            if (i > 0)
            {
                builder.Append(' ');
            }

            builder.Append(hex, i, 2);
        }

        return builder.ToString();
    }

    /// <summary>十六进制文本转字节数组（支持空格、逗号、分号分隔与 0x 前缀）</summary>
    public static bool TryParseHex(string text, out byte[] data)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var ch in text)
        {
            if (char.IsWhiteSpace(ch) || ch is ',' or ';')
            {
                continue;
            }

            builder.Append(ch);
        }

        // 去掉 0x 前缀，便于粘贴带前缀的十六进制内容
        var cleaned = builder.ToString().Replace("0x", string.Empty, StringComparison.OrdinalIgnoreCase);
        data = [];
        if (cleaned.Length % 2 != 0)
        {
            return false;
        }

        try
        {
            data = Convert.FromHexString(cleaned);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}