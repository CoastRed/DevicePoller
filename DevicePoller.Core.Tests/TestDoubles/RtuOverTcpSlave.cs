using System.Net;
using System.Net.Sockets;

namespace DevicePoller.Core.Tests.TestDoubles;

/// <summary>
/// 本机假 RTU over TCP 从站：读保持寄存器返回固定值，写单寄存器原样回显；
/// 回复分两段发送以模拟网络分包
/// </summary>
internal sealed class RtuOverTcpSlave : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stopping = new();

    public RtuOverTcpSlave()
    {
        _listener.Start();
        _ = AcceptAsync();
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    /// <summary>收到的请求帧</summary>
    public List<byte[]> Requests { get; } = [];

    public void Dispose()
    {
        _stopping.Cancel();
        _listener.Stop();
    }

    public static byte[] WithCrc(params byte[] body)
    {
        ushort crc = 0xFFFF;
        foreach (var b in body)
        {
            crc ^= b;
            for (var i = 0; i < 8; i++)
            {
                crc = (ushort)((crc & 1) != 0 ? (crc >> 1) ^ 0xA001 : crc >> 1);
            }
        }

        return [.. body, (byte)(crc & 0xFF), (byte)(crc >> 8)];
    }

    private async Task AcceptAsync()
    {
        try
        {
            while (!_stopping.IsCancellationRequested)
            {
                _ = ServeAsync(await _listener.AcceptTcpClientAsync(_stopping.Token));
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
        {
            // 测试结束
        }
    }

    private async Task ServeAsync(TcpClient peer)
    {
        using (peer)
        {
            try
            {
                var stream = peer.GetStream();
                var frame = new byte[8];
                while (true)
                {
                    await stream.ReadExactlyAsync(frame, _stopping.Token);
                    lock (Requests)
                    {
                        Requests.Add([.. frame]);
                    }

                    var response = frame[1] == 0x03 ? ReadResponse(frame) : [.. frame];
                    await stream.WriteAsync(response.AsMemory(0, 3), _stopping.Token);
                    await Task.Delay(30, _stopping.Token);
                    await stream.WriteAsync(response.AsMemory(3), _stopping.Token);
                }
            }
            catch (Exception ex) when (ex is OperationCanceledException or IOException)
            {
                // 客户端断开或测试结束
            }
        }
    }

    // 第 n 个寄存器返回 0x1200 + 起始地址 + n
    private static byte[] ReadResponse(byte[] request)
    {
        var start = (request[2] << 8) | request[3];
        var count = (request[4] << 8) | request[5];
        var body = new List<byte> { request[0], 0x03, (byte)(count * 2) };
        for (var i = 0; i < count; i++)
        {
            var value = 0x1200 + start + i;
            body.Add((byte)(value >> 8));
            body.Add((byte)value);
        }

        return WithCrc([.. body]);
    }
}
