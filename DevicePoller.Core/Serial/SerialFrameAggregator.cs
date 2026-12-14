namespace DevicePoller.Core.Serial;

/// <summary>
/// 纯逻辑串口分帧聚合器（零硬件依赖，支持超时合包、换行切分与原始透传）
/// </summary>
public sealed class SerialFrameAggregator : IDisposable
{
    #region 字段与构造

    /// <summary>默认单帧上限保护（16 KB，防止无换行连续流撑爆内存）</summary>
    public const int DefaultMaxFrameBytes = 16 * 1024;

    private readonly Action<byte[]> _onFrameReady;
    private readonly TimeProvider _timeProvider;
    private readonly int _maxFrameBytes;
    private readonly object _sync = new();
    private readonly List<byte> _buffer = new(512);
    private ITimer? _timeoutTimer;
    private SerialFrameMode _mode;
    private int _timeoutMilliseconds;
    private bool _disposed;

    public SerialFrameAggregator(
        Action<byte[]> onFrameReady,
        SerialFrameMode mode = SerialFrameMode.Timeout,
        int timeoutMilliseconds = 20,
        int maxFrameBytes = DefaultMaxFrameBytes,
        TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(onFrameReady);
        if (maxFrameBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxFrameBytes), "最大帧长度必须大于 0");
        }

        _onFrameReady = onFrameReady;
        _mode = mode;
        _timeoutMilliseconds = Math.Clamp(timeoutMilliseconds, 0, SerialSessionSettings.MaxFrameTimeoutMilliseconds);
        _maxFrameBytes = maxFrameBytes;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    #endregion

    #region 配置更新与写入

    /// <summary>动态更新分帧策略（切换前先把缓冲中的残余字节冲刷输出）</summary>
    public void Configure(SerialFrameMode mode, int timeoutMilliseconds)
    {
        byte[]? pending = null;
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _mode = mode;
            _timeoutMilliseconds = Math.Clamp(timeoutMilliseconds, 0, SerialSessionSettings.MaxFrameTimeoutMilliseconds);
            StopTimerLocked();
            pending = TakeBufferLocked();
        }

        EmitFrame(pending);
    }

    /// <summary>追加一批底层新接收到的字节，并按当前策略触发一帧或多帧回调</summary>
    public void Append(ReadOnlySpan<byte> chunk)
    {
        if (chunk.IsEmpty)
        {
            return;
        }

        List<byte[]>? framesToEmit = null;
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            switch (_mode)
            {
                case SerialFrameMode.Raw:
                    framesToEmit = [chunk.ToArray()];
                    break;

                case SerialFrameMode.LineBreak:
                    framesToEmit = AppendLineBreakLocked(chunk);
                    break;

                default:
                    framesToEmit = AppendTimeoutLocked(chunk);
                    break;
            }
        }

        if (framesToEmit is not null)
        {
            foreach (var frame in framesToEmit)
            {
                EmitFrame(frame);
            }
        }
    }

    /// <summary>主动冲刷当前内部缓存中的未输出字节（关闭串口或切换模式时调用）</summary>
    public void Flush()
    {
        byte[]? pending;
        lock (_sync)
        {
            StopTimerLocked();
            pending = TakeBufferLocked();
        }

        EmitFrame(pending);
    }

    /// <summary>清空尚未输出的缓冲并停止内部定时器</summary>
    public void Clear()
    {
        lock (_sync)
        {
            StopTimerLocked();
            _buffer.Clear();
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _timeoutTimer?.Dispose();
            _timeoutTimer = null;
            _buffer.Clear();
        }
    }

    #endregion

    #region 私有辅助

    private List<byte[]>? AppendTimeoutLocked(ReadOnlySpan<byte> chunk)
    {
        if (_timeoutMilliseconds <= 0)
        {
            return [chunk.ToArray()];
        }

        List<byte[]>? frames = null;
        var offset = 0;
        while (offset < chunk.Length)
        {
            var remainingSpace = _maxFrameBytes - _buffer.Count;
            var take = Math.Min(remainingSpace, chunk.Length - offset);
            for (var i = 0; i < take; i++)
            {
                _buffer.Add(chunk[offset + i]);
            }

            offset += take;
            if (_buffer.Count >= _maxFrameBytes)
            {
                StopTimerLocked();
                frames ??= [];
                frames.Add(_buffer.ToArray());
                _buffer.Clear();
            }
        }

        if (_buffer.Count > 0)
        {
            ResetTimerLocked();
        }

        return frames;
    }

    private List<byte[]>? AppendLineBreakLocked(ReadOnlySpan<byte> chunk)
    {
        List<byte[]>? frames = null;
        foreach (var b in chunk)
        {
            _buffer.Add(b);
            if (b == (byte)'\n' || _buffer.Count >= _maxFrameBytes)
            {
                frames ??= [];
                frames.Add(_buffer.ToArray());
                _buffer.Clear();
            }
        }

        return frames;
    }

    private void ResetTimerLocked()
    {
        var dueTime = TimeSpan.FromMilliseconds(_timeoutMilliseconds);
        if (_timeoutTimer is null)
        {
            _timeoutTimer = _timeProvider.CreateTimer(OnTimeoutElapsed, null, dueTime, Timeout.InfiniteTimeSpan);
        }
        else
        {
            _timeoutTimer.Change(dueTime, Timeout.InfiniteTimeSpan);
        }
    }

    private void StopTimerLocked()
    {
        _timeoutTimer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    private void OnTimeoutElapsed(object? state)
    {
        byte[]? pending;
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            pending = TakeBufferLocked();
        }

        EmitFrame(pending);
    }

    private byte[]? TakeBufferLocked()
    {
        if (_buffer.Count == 0)
        {
            return null;
        }

        var frame = _buffer.ToArray();
        _buffer.Clear();
        return frame;
    }

    private void EmitFrame(byte[]? frame)
    {
        if (frame is { Length: > 0 })
        {
            _onFrameReady(frame);
        }
    }

    #endregion
}