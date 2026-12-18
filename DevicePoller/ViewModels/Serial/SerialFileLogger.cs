using System.Text;
using System.Threading.Channels;

namespace DevicePoller.ViewModels.Serial;

/// <summary>串口实时异步日志落盘器（独立于 UI 5000 条裁剪，支持文本日志与原始 RX 二进制流）</summary>
public sealed class SerialFileLogger : IAsyncDisposable
{
    #region 字段与构造

    private sealed record LogWriteItem(string? TextLine, byte[]? BinaryBytes);

    private readonly string? _filePath;
    private readonly bool _binaryMode;
    private readonly Action<string>? _onWriteError;
    private readonly Channel<LogWriteItem> _channel;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _writerTask;
    private volatile bool _failed;
    private bool _disposed;

    public SerialFileLogger(string filePath, bool binaryMode, Action<string>? onWriteError = null)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("日志落盘路径不能为空", nameof(filePath));
        }

        _filePath = filePath;
        _binaryMode = binaryMode;
        _onWriteError = onWriteError;
        _channel = CreateChannel();

        var directory = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        // 在构造阶段打开目标文件以立即暴露非法路径或无写权限问题
        var stream = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.Read, 8192, useAsync: true);
        _writerTask = Task.Run(() => ConsumeLoopAsync(stream), CancellationToken.None);
    }

    /// <summary>按已打开的可写流落盘（移动端系统选择器返回的流，拿不到本地路径）；流的释放随本对象 DisposeAsync</summary>
    public SerialFileLogger(Stream stream, bool binaryMode, Action<string>? onWriteError = null)
    {
        ArgumentNullException.ThrowIfNull(stream);
        _binaryMode = binaryMode;
        _onWriteError = onWriteError;
        _channel = CreateChannel();
        _writerTask = Task.Run(() => ConsumeLoopAsync(stream), CancellationToken.None);
    }

    private Channel<LogWriteItem> CreateChannel()
        => Channel.CreateUnbounded<LogWriteItem>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false,
        });

    #endregion

    #region 属性与写入

    /// <summary>目标文件路径（按流构造时为 null）</summary>
    public string? FilePath => _filePath;

    /// <summary>是否为原始二进制落盘模式（仅写 RX 字节）</summary>
    public bool BinaryMode => _binaryMode;

    /// <summary>落盘是否正常运行</summary>
    public bool IsActive => !_disposed && !_failed;

    /// <summary>把单条日志入队等待后台异步落盘</summary>
    public void Enqueue(SerialLogEntry entry)
    {
        if (!IsActive)
        {
            return;
        }

        if (_binaryMode)
        {
            if (entry.IsIncoming && entry.RawBytes.Length > 0)
            {
                _channel.Writer.TryWrite(new LogWriteItem(null, entry.RawBytes));
            }
        }
        else
        {
            _channel.Writer.TryWrite(new LogWriteItem(entry.FormatExportLine(), null));
        }
    }


    /// <summary>直接把格式化文本行入队等待异步落盘（仅文本模式生效）</summary>
    public void EnqueueText(string line)
    {
        if (!IsActive || _binaryMode || string.IsNullOrEmpty(line))
        {
            return;
        }

        _channel.Writer.TryWrite(new LogWriteItem(line, null));
    }

    /// <summary>直接把原始接收字节入队等待异步落盘（仅二进制模式生效）</summary>
    public void EnqueueBinary(byte[] data)
    {
        if (!IsActive || !_binaryMode || data.Length == 0)
        {
            return;
        }

        _channel.Writer.TryWrite(new LogWriteItem(null, data));
    }
    /// <summary>刷完队列并安全关闭文件流</summary>
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _channel.Writer.TryComplete();
        try
        {
            await _writerTask.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            await _cts.CancelAsync().ConfigureAwait(false);
        }
        finally
        {
            _cts.Dispose();
        }
    }

    #endregion

    #region 后台消费

    private async Task ConsumeLoopAsync(Stream stream)
    {
        try
        {
            await using (stream.ConfigureAwait(false))
            {
                var writer = _binaryMode
                    ? null
                    : new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), bufferSize: 4096, leaveOpen: true);
                try
                {
                    await foreach (var item in _channel.Reader.ReadAllAsync(_cts.Token).ConfigureAwait(false))
                    {
                        if (_binaryMode)
                        {
                            if (item.BinaryBytes is { Length: > 0 })
                            {
                                await stream.WriteAsync(item.BinaryBytes.AsMemory(), _cts.Token).ConfigureAwait(false);
                            }
                        }
                        else if (writer is not null && item.TextLine is not null)
                        {
                            await writer.WriteLineAsync(item.TextLine.AsMemory(), _cts.Token).ConfigureAwait(false);
                            await writer.FlushAsync(_cts.Token).ConfigureAwait(false);
                        }

                        // 每条记录立即刷盘，保证异常掉电或即时查看文件时数据不丢失
                        await stream.FlushAsync(_cts.Token).ConfigureAwait(false);
                    }
                }
                finally
                {
                    if (writer is not null)
                    {
                        await writer.DisposeAsync().ConfigureAwait(false);
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            // 释放阶段取消
        }
        catch (Exception ex)
        {
            _failed = true;
            _onWriteError?.Invoke(ex.Message);
        }
    }

    #endregion
}