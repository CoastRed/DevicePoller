using System.Text;
using DevicePoller.Core.Messaging;
using DevicePoller.ViewModels.Serial;
using Xunit;

namespace DevicePoller.Core.Tests.ViewModels.Serial;

public sealed class SerialFileLoggerTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "dp_serial_log_" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task 文本模式异步落盘完整写入收发与系统日志()
    {
        var path = Path.Combine(_tempDir, "session.log");
        await using (var logger = new SerialFileLogger(path, binaryMode: false))
        {
            logger.Enqueue(new SerialLogEntry(DateTimeOffset.UtcNow, SerialLogDirection.Tx, "AT+VER?"u8.ToArray(), false, TextEncodingKind.Utf8));
            logger.Enqueue(new SerialLogEntry(DateTimeOffset.UtcNow, SerialLogDirection.Rx, [0x01, 0x03], true, TextEncodingKind.Utf8));
        }

        var lines = await File.ReadAllLinesAsync(path);
        Assert.Equal(2, lines.Length);
        Assert.Contains("[TX]", lines[0]);
        Assert.Contains("01 03", lines[1]);
    }

    [Fact]
    public async Task 二进制模式仅落盘原始RX字节流()
    {
        var path = Path.Combine(_tempDir, "raw.bin");
        await using (var logger = new SerialFileLogger(path, binaryMode: true))
        {
            logger.Enqueue(new SerialLogEntry(DateTimeOffset.UtcNow, SerialLogDirection.Tx, [0xAA, 0xBB], true, TextEncodingKind.Utf8));
            logger.Enqueue(new SerialLogEntry(DateTimeOffset.UtcNow, SerialLogDirection.Rx, [0x01, 0x02], true, TextEncodingKind.Utf8));
            logger.Enqueue(new SerialLogEntry(DateTimeOffset.UtcNow, SerialLogDirection.Rx, [0x03, 0x04], true, TextEncodingKind.Utf8));
        }

        var bytes = await File.ReadAllBytesAsync(path);
        Assert.Equal([0x01, 0x02, 0x03, 0x04], bytes);
    }

    [Fact]
    public async Task 流式构造_文本模式按行写入并在释放后关闭流()
    {
        using var stream = new MemoryStream();
        await using (var logger = new SerialFileLogger(stream, binaryMode: false))
        {
            Assert.Null(logger.FilePath);
            logger.EnqueueText("第一行");
            logger.EnqueueText("第二行");
        }

        Assert.False(stream.CanRead);
        Assert.Equal($"第一行{Environment.NewLine}第二行{Environment.NewLine}", Encoding.UTF8.GetString(stream.ToArray()));
    }

    [Fact]
    public async Task 流式构造_二进制模式仅落盘原始RX字节流()
    {
        using var stream = new MemoryStream();
        await using (var logger = new SerialFileLogger(stream, binaryMode: true))
        {
            logger.EnqueueText("文本在二进制模式下被忽略");
            logger.EnqueueBinary([0x0A, 0x0B]);
            logger.EnqueueBinary([0x0C]);
        }

        Assert.Equal([0x0A, 0x0B, 0x0C], stream.ToArray());
    }
}