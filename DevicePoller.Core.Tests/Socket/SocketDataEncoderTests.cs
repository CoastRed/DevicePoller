using DevicePoller.Core.Socket;
using Xunit;

namespace DevicePoller.Core.Tests.Socket;

public sealed class SocketDataEncoderTests
{
    [Fact]
    public void TryParse_十六进制支持分隔符与0x前缀()
    {
        Assert.True(SocketDataEncoder.TryParse("A1 B2 03", true, out var spaced));
        Assert.Equal([0xA1, 0xB2, 0x03], spaced);

        Assert.True(SocketDataEncoder.TryParse("0xA1,0xB2;0x03", true, out var prefixed));
        Assert.Equal([0xA1, 0xB2, 0x03], prefixed);

        Assert.True(SocketDataEncoder.TryParse("a1b203", true, out var compact));
        Assert.Equal([0xA1, 0xB2, 0x03], compact);
    }

    [Fact]
    public void TryParse_十六进制长度为奇数或含非法字符时解析失败()
    {
        Assert.False(SocketDataEncoder.TryParse("A1 B2 3", true, out _));
        Assert.False(SocketDataEncoder.TryParse("G1", true, out _));
        Assert.Empty(Array.Empty<byte>());
    }

    [Fact]
    public void TryParse_ASCII模式按UTF8编码()
    {
        Assert.True(SocketDataEncoder.TryParse("AB", false, out var data));
        Assert.Equal([0x41, 0x42], data);
    }

    [Fact]
    public void ToDisplayText_十六进制两位一组以空格分隔()
    {
        var text = SocketDataEncoder.ToDisplayText([0x0A, 0xFF, 0x01], true);
        Assert.Equal("0A FF 01", text);
        Assert.Equal(string.Empty, SocketDataEncoder.ToDisplayText([], true));
    }

    [Fact]
    public void ToDisplayText_ASCII模式按UTF8解码()
    {
        Assert.Equal("AB", SocketDataEncoder.ToDisplayText([0x41, 0x42], false));
    }


    [Fact]

    public void FormatHexText_清洗分隔符并每两位加空格()

    {

        Assert.Equal("01 02 03", SocketDataEncoder.FormatHexText("010203"));

        Assert.Equal("01 02 03", SocketDataEncoder.FormatHexText("01,02;03"));

        Assert.Equal("01 02 03", SocketDataEncoder.FormatHexText("0x010x020x03"));

        Assert.Equal("AB CD", SocketDataEncoder.FormatHexText("abcd"));

        Assert.Equal("01 0", SocketDataEncoder.FormatHexText("010"));

        Assert.Equal(string.Empty, SocketDataEncoder.FormatHexText("  "));

        Assert.Equal(string.Empty, SocketDataEncoder.FormatHexText(null));

    }
}
