using DevicePoller.Core.Serial;
using Xunit;

namespace DevicePoller.Core.Tests.Serial;

public sealed class SerialFrameAggregatorTests
{
    private sealed class ManualTimeProvider : TimeProvider
    {
        private readonly List<ManualTimer> _timers = [];
        private DateTimeOffset _utcNow = new(2026, 12, 13, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new ManualTimer(this, callback, state, dueTime);
            _timers.Add(timer);
            return timer;
        }

        public void Advance(TimeSpan delta)
        {
            _utcNow += delta;
            foreach (var timer in _timers.ToArray())
            {
                if (timer.IsDue(_utcNow))
                {
                    timer.Fire();
                }
            }
        }

        private sealed class ManualTimer : ITimer
        {
            private readonly ManualTimeProvider _owner;
            private readonly TimerCallback _callback;
            private readonly object? _state;
            private DateTimeOffset? _dueAt;
            private bool _disposed;

            public ManualTimer(ManualTimeProvider owner, TimerCallback callback, object? state, TimeSpan dueTime)
            {
                _owner = owner;
                _callback = callback;
                _state = state;
                Change(dueTime, Timeout.InfiniteTimeSpan);
            }

            public bool IsDue(DateTimeOffset now) => !_disposed && _dueAt is not null && now >= _dueAt.Value;

            public void Fire()
            {
                _dueAt = null;
                _callback(_state);
            }

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                if (_disposed)
                {
                    return false;
                }

                _dueAt = dueTime == Timeout.InfiniteTimeSpan ? null : _owner._utcNow + dueTime;
                return true;
            }

            public void Dispose()
            {
                _disposed = true;
                _dueAt = null;
            }

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }

    [Fact]
    public void Timeout模式_间隔小于超时阈值合并为一帧_超时后输出()
    {
        var clock = new ManualTimeProvider();
        var frames = new List<byte[]>();
        using var aggregator = new SerialFrameAggregator(frames.Add, SerialFrameMode.Timeout, timeoutMilliseconds: 20, timeProvider: clock);

        aggregator.Append([0x01, 0x03]);
        clock.Advance(TimeSpan.FromMilliseconds(10));
        Assert.Empty(frames);

        aggregator.Append([0x00, 0x00, 0x00, 0x02]);
        clock.Advance(TimeSpan.FromMilliseconds(19));
        Assert.Empty(frames);

        clock.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Single(frames);
        Assert.Equal([0x01, 0x03, 0x00, 0x00, 0x00, 0x02], frames[0]);
    }

    [Fact]
    public void Timeout模式_超时为0时立即输出不合包()
    {
        var frames = new List<byte[]>();
        using var aggregator = new SerialFrameAggregator(frames.Add, SerialFrameMode.Timeout, timeoutMilliseconds: 0);

        aggregator.Append([0xAA]);
        aggregator.Append([0xBB]);

        Assert.Equal(2, frames.Count);
        Assert.Equal([0xAA], frames[0]);
        Assert.Equal([0xBB], frames[1]);
    }

    [Fact]
    public void LineBreak模式_按LF切分并支持跨片与最大帧保护()
    {
        var frames = new List<byte[]>();
        using var aggregator = new SerialFrameAggregator(frames.Add, SerialFrameMode.LineBreak, maxFrameBytes: 8);

        aggregator.Append("OK\r"u8);
        Assert.Empty(frames);

        aggregator.Append("\nAT"u8);
        Assert.Single(frames);
        Assert.Equal("OK\r\n"u8.ToArray(), frames[0]);

        // 无换行且累计达 8 字节上限时强制切出一帧保护内存
        aggregator.Append("1234567"u8);
        Assert.Equal(2, frames.Count);
        Assert.Equal("AT123456"u8.ToArray(), frames[1]);

        aggregator.Flush();
        Assert.Equal(3, frames.Count);
        Assert.Equal("7"u8.ToArray(), frames[2]);
    }

    [Fact]
    public void Raw模式_原样即时透传每一块()
    {
        var frames = new List<byte[]>();
        using var aggregator = new SerialFrameAggregator(frames.Add, SerialFrameMode.Raw);

        aggregator.Append([0x01, 0x02]);
        aggregator.Append([0x03]);

        Assert.Equal(2, frames.Count);
        Assert.Equal([0x01, 0x02], frames[0]);
        Assert.Equal([0x03], frames[1]);
    }

    [Fact]
    public void Configure切换模式时自动冲刷残留缓冲()
    {
        var clock = new ManualTimeProvider();
        var frames = new List<byte[]>();
        using var aggregator = new SerialFrameAggregator(frames.Add, SerialFrameMode.Timeout, 50, timeProvider: clock);

        aggregator.Append([0x10, 0x20]);
        Assert.Empty(frames);

        aggregator.Configure(SerialFrameMode.Raw, 0);
        Assert.Single(frames);
        Assert.Equal([0x10, 0x20], frames[0]);
    }
}