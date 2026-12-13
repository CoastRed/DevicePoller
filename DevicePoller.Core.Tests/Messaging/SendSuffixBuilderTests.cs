using DevicePoller.Core.Messaging;
using Xunit;

namespace DevicePoller.Core.Tests.Messaging;

public sealed class SendSuffixBuilderTests
{
    private static readonly byte[] AsciiVector = "123456789"u8.ToArray();

    [Fact]
    public void Crc16Modbus_标准向量低字节在前()
    {
        SendSuffixBuilder.TryBuild(AsciiVector, SendChecksumMode.Crc16Modbus, SendTerminatorMode.None, string.Empty, useHex: false, out var result, out _);

        Assert.Equal([0x37, 0x4B], result[^2..]);
    }

    [Fact]
    public void Crc16Ccitt_标准向量高字节在前()
    {
        SendSuffixBuilder.TryBuild(AsciiVector, SendChecksumMode.Crc16Ccitt, SendTerminatorMode.None, string.Empty, useHex: false, out var result, out _);

        Assert.Equal([0x31, 0xC3], result[^2..]);
    }

    [Fact]
    public void Crc16X25_标准向量低字节在前()
    {
        SendSuffixBuilder.TryBuild(AsciiVector, SendChecksumMode.Crc16X25, SendTerminatorMode.None, string.Empty, useHex: false, out var result, out _);

        Assert.Equal([0x6E, 0x90], result[^2..]);
    }

    [Fact]
    public void Sum8_取低八位()
    {
        var data = new byte[] { 0x01, 0x02, 0x03 };

        SendSuffixBuilder.TryBuild(data, SendChecksumMode.Sum8, SendTerminatorMode.None, string.Empty, useHex: true, out var result, out _);

        Assert.Equal(new byte[] { 0x01, 0x02, 0x03, 0x06 }, result);
    }

    [Fact]
    public void XorBcc_逐字节异或()
    {
        var data = new byte[] { 0xB1, 0x22 };

        SendSuffixBuilder.TryBuild(data, SendChecksumMode.XorBcc, SendTerminatorMode.None, string.Empty, useHex: true, out var result, out _);

        Assert.Equal(new byte[] { 0xB1, 0x22, 0x93 }, result);
    }

    [Fact]
    public void Lrc_求和取补单字节()
    {
        var data = new byte[] { 0x01, 0x02, 0x03 };

        SendSuffixBuilder.TryBuild(data, SendChecksumMode.Lrc, SendTerminatorMode.None, string.Empty, useHex: true, out var result, out _);

        Assert.Equal(new byte[] { 0x01, 0x02, 0x03, 0xFA }, result);
    }

    [Fact]
    public void 全部附加为空时输出等于原始数据()
    {
        var data = new byte[] { 0xAA, 0x55 };

        SendSuffixBuilder.TryBuild(data, SendChecksumMode.None, SendTerminatorMode.None, string.Empty, useHex: true, out var result, out _);

        Assert.Equal(data, result);
    }

    [Fact]
    public void 叠加顺序为原始数据_校验_结束符_自定义尾串()
    {
        SendSuffixBuilder.TryBuild(AsciiVector, SendChecksumMode.Crc16Modbus, SendTerminatorMode.Cr, "AA 55", useHex: true, out var result, out _);

        Assert.Equal(14, result.Length);
        Assert.Equal(AsciiVector, result[..9]);
        Assert.Equal([0x37, 0x4B], result[9..11]);
        Assert.Equal([0x0D], result[11..12]);
        Assert.Equal([0xAA, 0x55], result[12..14]);
    }

    [Fact]
    public void 自定义尾串HEX解析失败返回错误键()
    {
        var ok = SendSuffixBuilder.TryBuild(AsciiVector, SendChecksumMode.None, SendTerminatorMode.None, "AA 5", useHex: true, out var result, out var errorKey);

        Assert.False(ok);
        Assert.Equal("Socket_LogCustomSuffixInvalid", errorKey);
        Assert.Empty(result);
    }
}