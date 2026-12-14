namespace DevicePoller.Core.Messaging;

/// <summary>发送附加内容构建器：按固定顺序拼接 原始数据 → 校验码 → 结束符 → 自定义尾串</summary>
public static class SendSuffixBuilder
{
    /// <summary>构建附加后的完整发送数据（默认 UTF-8 解析自定义文本尾串）；自定义尾串解析失败返回错误资源键</summary>
    public static bool TryBuild(
        byte[] data,
        SendChecksumMode checksumMode,
        SendTerminatorMode terminatorMode,
        string customSuffix,
        bool useHex,
        out byte[] result,
        out string errorKey)
        => TryBuild(data, checksumMode, terminatorMode, customSuffix, useHex, TextEncodingKind.Utf8, out result, out errorKey);

    /// <summary>按指定字符编码构建附加后的完整发送数据；自定义尾串解析失败返回错误资源键</summary>
    public static bool TryBuild(
        byte[] data,
        SendChecksumMode checksumMode,
        SendTerminatorMode terminatorMode,
        string customSuffix,
        bool useHex,
        TextEncodingKind encodingKind,
        out byte[] result,
        out string errorKey)
    {
        // 自定义尾串附加在最后且不参与校验计算，解析规则与会话编码模式一致
        var customBytes = Array.Empty<byte>();
        if (!string.IsNullOrWhiteSpace(customSuffix))
        {
            if (!MessageDataEncoder.TryParse(customSuffix, useHex, encodingKind, out customBytes))
            {
                result = [];
                errorKey = "Socket_LogCustomSuffixInvalid";
                return false;
            }
        }

        var checksum = ComputeChecksum(data, checksumMode);
        var terminator = BuildTerminator(terminatorMode);
        result = new byte[data.Length + checksum.Length + terminator.Length + customBytes.Length];
        var offset = 0;
        data.CopyTo(result, offset);
        offset += data.Length;
        checksum.CopyTo(result, offset);
        offset += checksum.Length;
        terminator.CopyTo(result, offset);
        offset += terminator.Length;
        customBytes.CopyTo(result, offset);
        errorKey = string.Empty;
        return true;
    }

    /// <summary>计算校验字节（只对用户原始输入计算）</summary>
    private static byte[] ComputeChecksum(byte[] data, SendChecksumMode mode) => mode switch
    {
        SendChecksumMode.Crc16Modbus => ToBytes(Crc16(data, 0xFFFF, 0xA001, reflected: true, xorOut: 0x0000), littleEndian: true),
        SendChecksumMode.Crc16Ccitt => ToBytes(Crc16(data, 0x0000, 0x1021, reflected: false, xorOut: 0x0000), littleEndian: false),
        SendChecksumMode.Crc16X25 => ToBytes(Crc16(data, 0xFFFF, 0x8408, reflected: true, xorOut: 0xFFFF), littleEndian: true),
        SendChecksumMode.Sum8 => [(byte)data.Sum(static b => b)],
        SendChecksumMode.XorBcc => [data.Aggregate((byte)0, static (acc, b) => (byte)(acc ^ b))],
        SendChecksumMode.Lrc => [(byte)((0x100 - data.Sum(static b => b)) & 0xFF)],
        _ => [],
    };

    /// <summary>通用 CRC16：reflected 为右移反射算法，否则左移非反射算法</summary>
    private static ushort Crc16(byte[] data, ushort init, ushort poly, bool reflected, ushort xorOut)
    {
        ushort crc = init;
        foreach (var b in data)
        {
            if (reflected)
            {
                crc ^= b;
                for (var i = 0; i < 8; i++)
                {
                    crc = (crc & 1) != 0 ? (ushort)((crc >> 1) ^ poly) : (ushort)(crc >> 1);
                }
            }
            else
            {
                crc ^= (ushort)(b << 8);
                for (var i = 0; i < 8; i++)
                {
                    crc = (crc & 0x8000) != 0 ? (ushort)((crc << 1) ^ poly) : (ushort)(crc << 1);
                }
            }
        }

        return (ushort)(crc ^ xorOut);
    }

    /// <summary>按字节序拆分 16 位校验值</summary>
    private static byte[] ToBytes(ushort value, bool littleEndian) => littleEndian
        ? [(byte)(value & 0xFF), (byte)(value >> 8)]
        : [(byte)(value >> 8), (byte)(value & 0xFF)];

    /// <summary>构建结束符字节</summary>
    private static byte[] BuildTerminator(SendTerminatorMode mode) => mode switch
    {
        SendTerminatorMode.Cr => [0x0D],
        SendTerminatorMode.Lf => [0x0A],
        SendTerminatorMode.Crlf => [0x0D, 0x0A],
        _ => [],
    };
}