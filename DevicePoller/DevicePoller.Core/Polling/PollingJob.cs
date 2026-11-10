using System.Diagnostics;
using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Modbus;

namespace DevicePoller.Core.Polling;

/// <summary>单次轮询结果快照（UI 线程调度由订阅方负责）</summary>
public sealed record PollingSnapshot(
    DateTime Timestamp,
    ushort StartAddress,
    ushort[] Registers,
    bool[] Coils,
    double ElapsedMilliseconds,
    string? Error);

/// <summary>
/// 单连接轮询作业：PeriodicTimer 驱动，串行读取并回调结果
/// 启停可重复；同一连接应只运行一个作业
/// </summary>
public sealed class PollingJob : IDisposable
{
    private readonly IProtocolClient client;
    private readonly PollingConfig config;
    private readonly Action<PollingSnapshot> onResult;
    private readonly byte slaveId;
    private CancellationTokenSource? cancellation;
    private Task? loop;

    public PollingJob(IProtocolClient client, PollingConfig config, byte slaveId, Action<PollingSnapshot> onResult)
    {
        this.client = client;
        this.config = config;
        this.slaveId = slaveId;
        this.onResult = onResult;
    }

    /// <summary>是否正在轮询</summary>
    public bool IsRunning => loop is not null;

    public void Start()
    {
        if (IsRunning)
        {
            return;
        }

        cancellation = new CancellationTokenSource();
        loop = Task.Run(() => RunAsync(cancellation.Token));
    }

    public void Stop()
    {
        if (cancellation is null)
        {
            return;
        }

        cancellation.Cancel();
        try
        {
            loop?.Wait(TimeSpan.FromSeconds(2));
        }
        catch (AggregateException)
        {
            // 循环内已捕获业务异常，此处仅吞掉取消传播
        }

        loop = null;
        cancellation.Dispose();
        cancellation = null;
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(Math.Max(50, config.IntervalMs)));
        while (await timer.WaitForNextTickAsync(cancellationToken))
        {
            var stopwatch = Stopwatch.StartNew();
            try
            {
                var snapshot = ReadOnce(stopwatch.ElapsedMilliseconds);
                onResult(snapshot);
            }
            catch (Exception ex)
            {
                onResult(new PollingSnapshot(DateTime.Now, config.StartAddress, [], [], stopwatch.ElapsedMilliseconds, ex.Message));
            }
        }
    }

    private PollingSnapshot ReadOnce(double elapsed)
    {
        var timestamp = DateTime.Now;
        return config.FunctionCode switch
        {
            ModbusFunctionCode.ReadCoils => new PollingSnapshot(timestamp, config.StartAddress, [], client.ReadCoils(slaveId, config.StartAddress, config.Count), elapsed, null),
            ModbusFunctionCode.ReadDiscreteInputs => new PollingSnapshot(timestamp, config.StartAddress, [], client.ReadDiscreteInputs(slaveId, config.StartAddress, config.Count), elapsed, null),
            ModbusFunctionCode.ReadInputRegisters => new PollingSnapshot(timestamp, config.StartAddress, client.ReadInputRegisters(slaveId, config.StartAddress, config.Count).ToArray(), [], elapsed, null),
            _ => new PollingSnapshot(timestamp, config.StartAddress, client.ReadHoldingRegisters(slaveId, config.StartAddress, config.Count).ToArray(), [], elapsed, null),
        };
    }

    public void Dispose()
    {
        Stop();
    }
}

