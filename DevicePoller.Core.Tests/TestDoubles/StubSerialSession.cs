using DevicePoller.Core.Serial;

namespace DevicePoller.Core.Tests.TestDoubles;

/// <summary>串口会话测试桩：可控打开结果、模拟接收数据、模拟拔线与记录发送帧</summary>
public sealed class StubSerialSession(SerialSessionSettings settings) : ISerialSession
{
    public SerialSessionSettings Settings { get; } = settings;

    public bool IsOpen { get; private set; }

    public SerialPinState PinState { get; set; } = new(true, false, false, true);

    public Exception? OpenException { get; set; }

    public List<byte[]> SentPayloads { get; } = [];

    public bool CurrentDtr { get; private set; } = settings.DtrEnable;

    public bool CurrentRts { get; private set; } = settings.RtsEnable;

    public int BreakCount { get; private set; }

    public int OpenCallCount { get; private set; }

    public int CloseCallCount { get; private set; }

    public Func<byte[], CancellationToken, Task>? OnSendAsync { get; set; }

    public event EventHandler<SerialDataReceivedEventArgs>? DataReceived;

    public event EventHandler<SerialStateChangedEventArgs>? StateChanged;

    public event EventHandler<SerialPinChangedEventArgs>? PinChanged;

    public Task OpenAsync(CancellationToken cancellationToken = default)
    {
        OpenCallCount++;
        if (OpenException is not null)
        {
            throw OpenException;
        }

        IsOpen = true;
        StateChanged?.Invoke(this, new SerialStateChangedEventArgs { IsOpen = true, Message = Settings.PortName });
        return Task.CompletedTask;
    }

    public Task CloseAsync()
    {
        CloseCallCount++;
        if (IsOpen)
        {
            IsOpen = false;
            StateChanged?.Invoke(this, new SerialStateChangedEventArgs { IsOpen = false, Message = Settings.PortName });
        }

        return Task.CompletedTask;
    }

    public async Task SendAsync(byte[] data, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsOpen)
        {
            throw new InvalidOperationException("串口未打开");
        }

        if (OnSendAsync is not null)
        {
            await OnSendAsync(data, cancellationToken);
        }

        SentPayloads.Add(data.ToArray());
    }

    public void SetDtr(bool enabled) => CurrentDtr = enabled;

    public void SetRts(bool enabled) => CurrentRts = enabled;

    public Task SendBreakAsync(int durationMilliseconds = 100, CancellationToken cancellationToken = default)
    {
        BreakCount++;
        return Task.CompletedTask;
    }

    public void SimulateReceive(byte[] data)
        => DataReceived?.Invoke(this, new SerialDataReceivedEventArgs { Data = data.ToArray() });

    public void SimulatePinChanged(SerialPinState pinState)
    {
        PinState = pinState;
        PinChanged?.Invoke(this, new SerialPinChangedEventArgs { PinState = pinState });
    }

    public void SimulateUnexpectedDisconnect(string reason = "USB 设备已移除")
    {
        IsOpen = false;
        StateChanged?.Invoke(this, new SerialStateChangedEventArgs
        {
            IsOpen = false,
            IsUnexpectedDisconnect = true,
            Message = reason,
        });
    }

    public ValueTask DisposeAsync()
    {
        IsOpen = false;
        return ValueTask.CompletedTask;
    }
}

/// <summary>串口会话工厂测试桩（支持按队列返回不同模拟会话以测试断线重连）</summary>
public sealed class StubSerialSessionFactory : ISerialSessionFactory
{
    private readonly Queue<Func<SerialSessionSettings, StubSerialSession>> _builders = new();

    public List<StubSerialSession> CreatedSessions { get; } = [];

    public void EnqueueBuilder(Func<SerialSessionSettings, StubSerialSession> builder)
        => _builders.Enqueue(builder);

    public ISerialSession Create(SerialSessionSettings settings)
    {
        var session = _builders.Count > 0 ? _builders.Dequeue()(settings) : new StubSerialSession(settings);
        CreatedSessions.Add(session);
        return session;
    }
}