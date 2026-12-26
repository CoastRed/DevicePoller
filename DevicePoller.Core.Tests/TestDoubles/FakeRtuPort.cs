using FluentModbus;

namespace DevicePoller.Core.Tests.TestDoubles;

/// <summary>内存串口：每次写入后备好固定回复，按每次最多 2 字节读出以模拟分片；无回复时按超时处理</summary>
internal sealed class FakeRtuPort(byte[] response) : IModbusRtuSerialPort
{
    private readonly Queue<byte> _pending = new();

    public string PortName => "fake";

    public bool IsOpen { get; private set; }

    public void Open() => IsOpen = true;

    public void Close() => IsOpen = false;

    public int Read(byte[] buffer, int offset, int count)
    {
        var length = Math.Min(2, Math.Min(count, _pending.Count));
        if (length == 0)
        {
            throw new TimeoutException();
        }

        for (var i = 0; i < length; i++)
        {
            buffer[offset + i] = _pending.Dequeue();
        }

        return length;
    }

    public Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken token)
        => Task.FromResult(Read(buffer, offset, count));

    public void Write(byte[] buffer, int offset, int count)
    {
        foreach (var value in response)
        {
            _pending.Enqueue(value);
        }
    }

    public Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken token)
    {
        Write(buffer, offset, count);
        return Task.CompletedTask;
    }
}
