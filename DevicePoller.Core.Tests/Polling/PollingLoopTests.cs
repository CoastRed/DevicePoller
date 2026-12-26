using System.Net;
using System.Net.Sockets;
using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Client;
using DevicePoller.Core.Polling;
using DevicePoller.Core.Tests.TestDoubles;
using FluentModbus;
using Xunit;

namespace DevicePoller.Core.Tests.Polling;

/// <summary>轮询周期的失败处理与取消：超时只跳过同从站，通道错误放弃本轮，取消后不再发请求</summary>
public sealed class PollingLoopTests
{
    private sealed record Point(byte SlaveId, int Index);

    private static readonly Point[] Points = [new(1, 0), new(2, 1), new(1, 2), new(2, 3)];

    private static IOException TcpTimeout()
        => new("超时", new SocketException((int)SocketError.TimedOut));

    [Fact]
    public void 失败分类_超时与通道错误()
    {
        Assert.Equal(CommunicationFailureKind.Timeout, CommunicationFailure.Classify(new TimeoutException()));
        Assert.Equal(CommunicationFailureKind.Timeout, CommunicationFailure.Classify(TcpTimeout()));
        Assert.Equal(CommunicationFailureKind.Channel, CommunicationFailure.Classify(new IOException("断开")));
        Assert.Equal(CommunicationFailureKind.Channel, CommunicationFailure.Classify(new SocketException((int)SocketError.ConnectionRefused)));
        Assert.Equal(CommunicationFailureKind.Channel, CommunicationFailure.Classify(new UnauthorizedAccessException()));
        Assert.Equal(CommunicationFailureKind.Other, CommunicationFailure.Classify(new InvalidOperationException()));
    }

    [Fact]
    public void 失败分类_从站异常码为协议错误()
    {
        using var server = new ModbusTcpServer();
        server.AddUnit(1);
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        server.Start(new IPEndPoint(IPAddress.Loopback, port));
        using var client = new ModbusTcpClient { ReadTimeout = 1000 };
        client.Connect(new IPEndPoint(IPAddress.Loopback, port), ModbusEndianness.BigEndian);

        var error = Assert.Throws<ModbusException>(() => client.ReadHoldingRegisters<ushort>(1, 65535, 2).ToArray());

        Assert.Equal(CommunicationFailureKind.Protocol, CommunicationFailure.Classify(error));
    }

    [Fact]
    public async Task 超时只跳过同一从站的剩余点位()
    {
        var requested = new List<int>();

        var results = await RunCycle(requested, point => point.SlaveId == 1 ? TcpTimeout() : null);

        Assert.Equal([0, 1, 3], requested);
        Assert.Equal([false, true, false, true], results.Select(r => r.Error is null));
    }

    [Fact]
    public async Task 通道错误放弃本轮剩余请求()
    {
        var requested = new List<int>();

        var results = await RunCycle(requested, point => point.Index == 1 ? new IOException("断开") : null);

        Assert.Equal([0, 1], requested);
        Assert.Equal([true, false, false, false], results.Select(r => r.Error is null));
    }

    [Fact]
    public async Task 超时后连接已断开_按通道错误处理()
    {
        var requested = new List<int>();
        var client = new StubProtocolClient { IsConnectedValue = false };

        await RunCycle(requested, _ => new TimeoutException(), client);

        Assert.Equal([0], requested);
    }

    [Fact]
    public async Task 协议错误只影响对应点位()
    {
        var requested = new List<int>();

        var results = await RunCycle(requested, point => point.Index == 0 ? new InvalidOperationException() : null);

        Assert.Equal([0, 1, 2, 3], requested);
        Assert.Equal([false, true, true, true], results.Select(r => r.Error is null));
    }

    [Fact]
    public async Task 取消后不再发请求也不回调结果()
    {
        using var cancellation = new CancellationTokenSource();
        var requested = 0;
        var delivered = 0;

        await PollingLoop.RunAsync(
            1,
            token => PollingLoop.RunCycleAsync(
                new StubProtocolClient(),
                Points,
                point => point.SlaveId,
                (_, _) =>
                {
                    requested++;
                    cancellation.Cancel();
                    return Task.FromResult("值");
                },
                token),
            (_, _) => delivered++,
            action => action(),
            cancellation.Token);

        Assert.Equal(1, requested);
        Assert.Equal(0, delivered);
    }

    private static Task<IReadOnlyList<PollResult<Point, string>>> RunCycle(
        List<int> requested,
        Func<Point, Exception?> failure,
        IProtocolClient? client = null)
        => PollingLoop.RunCycleAsync(
            client ?? new StubProtocolClient(),
            Points,
            point => point.SlaveId,
            (_, point) =>
            {
                requested.Add(point.Index);
                return failure(point) is { } error ? Task.FromException<string>(error) : Task.FromResult("值");
            },
            CancellationToken.None);
}
