namespace DevicePoller.Core.Logging;

/// <summary>
/// 收集当前线程上一次请求收发的原始字节。Modbus 客户端的同步读写与记录层在同一线程，
/// 因此共享通道上的帧也能准确归属到发起请求的连接
/// </summary>
public sealed class FrameCapture : IDisposable
{
    [ThreadStatic]
    private static FrameCapture? _current;

    private readonly FrameCapture? _previous;
    private readonly List<byte> _sent = [];
    private readonly List<byte> _received = [];

    private FrameCapture(FrameCapture? previous) => _previous = previous;

    /// <summary>当前线程正在进行的采集；null 表示不采集</summary>
    public static FrameCapture? Current => _current;

    public static FrameCapture Begin() => _current = new FrameCapture(_current);

    public byte[] Sent => [.. _sent];

    public byte[] Received => [.. _received];

    public void Dispose() => _current = _previous;

    internal void AddSent(ReadOnlySpan<byte> bytes) => _sent.AddRange(bytes);

    internal void AddReceived(ReadOnlySpan<byte> bytes) => _received.AddRange(bytes);
}
