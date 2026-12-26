using DevicePoller.Core.Logging;
using FluentModbus;

namespace DevicePoller.Core.Modbus;

/// <summary>
/// RTU 串口旁路：收发字节同时记入当前线程的 FrameCapture。
/// 只有同步读写能归属到请求（异步续体可能换线程），本项目的客户端只用同步接口
/// </summary>
public sealed class TappingRtuSerialPort(IModbusRtuSerialPort inner) : IModbusRtuSerialPort
{
    public string PortName => inner.PortName;

    public bool IsOpen => inner.IsOpen;

    public void Open() => inner.Open();

    public void Close() => inner.Close();

    public int Read(byte[] buffer, int offset, int count)
    {
        var length = inner.Read(buffer, offset, count);
        FrameCapture.Current?.AddReceived(buffer.AsSpan(offset, length));
        return length;
    }

    public Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken token)
        => inner.ReadAsync(buffer, offset, count, token);

    public void Write(byte[] buffer, int offset, int count)
    {
        FrameCapture.Current?.AddSent(buffer.AsSpan(offset, count));
        inner.Write(buffer, offset, count);
    }

    public Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken token)
        => inner.WriteAsync(buffer, offset, count, token);
}
