using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using DevicePoller.Core.Modbus;
using Xunit;

namespace DevicePoller.Core.Tests.Modbus;

/// <summary>自持 TCP 连接后的超时与对端关闭处理</summary>
public sealed class ModbusTransportTests
{
    [Fact]
    public void 从站无响应_按连接超时返回()
    {
        using var listener = new LoopbackListener();
        using var client = Connect(listener.Port, 300);
        using var accepted = listener.Accept();

        var stopwatch = Stopwatch.StartNew();
        Assert.Throws<IOException>(() => client.ReadHoldingRegisters(1, 0, 1));

        Assert.InRange(stopwatch.ElapsedMilliseconds, 250, 2000);
    }

    [Fact]
    public async Task 对端关闭空闲连接后首次写入_自动重连且只发送一次()
    {
        using var listener = new LoopbackListener();
        using var client = Connect(listener.Port, 2000);
        listener.Accept().Dispose();
        await Task.Delay(200);

        // 重连后的连接上原样回显写单个寄存器请求（功能码 06 的正常响应）
        var requests = 0;
        var serving = Task.Run(async () =>
        {
            using var peer = listener.Accept();
            var stream = peer.GetStream();
            var frame = new byte[12];
            while (true)
            {
                try
                {
                    await stream.ReadExactlyAsync(frame);
                }
                catch (IOException)
                {
                    // 客户端断开
                    return;
                }

                requests++;
                await stream.WriteAsync(frame);
            }
        });

        client.WriteSingleRegister(1, 10, 0x0005);
        client.Disconnect();
        await serving;

        Assert.Equal(1, requests);
    }

    private static ModbusProtocolClient Connect(int port, int timeoutMilliseconds)
    {
        var client = new ModbusProtocolClient(new ModbusConnectionSettings
        {
            Host = IPAddress.Loopback.ToString(),
            Port = port,
            TimeoutMilliseconds = timeoutMilliseconds,
        });
        client.Connect();
        return client;
    }

    private sealed class LoopbackListener : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

        public LoopbackListener() => _listener.Start();

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public TcpClient Accept() => _listener.AcceptTcpClient();

        public void Dispose() => _listener.Stop();
    }
}
