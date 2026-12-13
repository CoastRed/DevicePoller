using DevicePoller.Core.Serial;
using Xunit;

namespace DevicePoller.Core.Tests.Serial;

public sealed class SerialSessionSettingsTests
{
    [Fact]
    public void TryValidate_校验端口波特率与数据位边界()
    {
        Assert.False(new SerialSessionSettings { PortName = "  " }.TryValidate(out var portErr));
        Assert.Equal("Serial_ErrPortRequired", portErr);

        Assert.False(new SerialSessionSettings { PortName = "COM3", BaudRate = 100 }.TryValidate(out var baudLow));
        Assert.Equal("Serial_ErrBaudRateRange", baudLow);

        Assert.False(new SerialSessionSettings { PortName = "COM3", BaudRate = 5_000_000 }.TryValidate(out var baudHigh));
        Assert.Equal("Serial_ErrBaudRateRange", baudHigh);

        Assert.False(new SerialSessionSettings { PortName = "COM3", DataBits = 9 }.TryValidate(out var bitsErr));
        Assert.Equal("Serial_ErrDataBitsRange", bitsErr);

        Assert.True(new SerialSessionSettings { PortName = "COM3", BaudRate = 115200, DataBits = 8 }.TryValidate(out var okErr));
        Assert.Equal(string.Empty, okErr);
    }

    [Fact]
    public void FormatFrameSpec与硬件流控判断符合预期()
    {
        var settings = new SerialSessionSettings
        {
            PortName = "COM3",
            DataBits = 7,
            Parity = SerialPortParity.Even,
            StopBits = SerialPortStopBits.OnePointFive,
            Handshake = SerialHandshake.RequestToSend,
        };

        Assert.Equal("7E1.5", settings.FormatFrameSpec());
        Assert.True(settings.IsRtsControlledByHardware);
        Assert.False((settings with { Handshake = SerialHandshake.XOnXOff }).IsRtsControlledByHardware);
    }
}