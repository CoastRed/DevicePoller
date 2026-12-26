using System.Net.Sockets;
using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Modbus;

namespace DevicePoller.Core.Tests.TestDoubles;

/// <summary>
/// IProtocolClient 测试桩：连接计数、并发跟踪、失败注入与寄存器回放
/// </summary>
internal sealed class StubProtocolClient : IProtocolClient, ITimeoutAdjustable
{
    // 按设置顺序记录超时，供共享通道用例断言
    public List<int> Timeouts { get; } = [];

    public int TimeoutMilliseconds
    {
        set => Timeouts.Add(value);
    }

    public int ConnectCount;
    public int DisconnectCount;
    public int DisposeCount;
    public bool IsConnectedValue = true;

    // 失败注入：连接前 N 次抛出指定异常
    public int FailConnectTimes;
    public Exception? ConnectException;

    // 失败注入：保持寄存器读取前 N 次抛出指定异常
    public int FailReadHoldingTimes;
    public Exception? ReadHoldingException;

    // 失败注入：写操作前 N 次抛出指定异常
    public int FailWriteTimes;
    public Exception? WriteException;

    // 回放：保持寄存器读取结果队列（按次弹出，空队列返回全零寄存器）
    public Queue<ushort[]> HoldingRegisterResults = new();

    // 最近一次保持寄存器/输入寄存器读取与写入参数
    public (byte SlaveId, ushort Start, ushort Count, int BlockRegisters) LastHoldingRead;
    public (byte SlaveId, ushort Start, ushort Count, int BlockRegisters) LastInputRead;
    public Queue<ushort[]> InputRegisterResults = new();
    public (byte SlaveId, ushort Start, ushort[] Values, int BlockRegisters) LastHoldingWrite;
    public (byte SlaveId, ushort Start, ushort Value) LastSingleWrite;
    public (byte SlaveId, ushort Start, bool[] Values) LastMultipleCoilWrite;

    // 并发跟踪（按读写操作计数，连接管理不计入）
    private int concurrent;
    public int MaxConcurrent;
    public int TotalOperations;
    public int OperationDelayMilliseconds;

    public void Connect()
    {
        ConnectCount++;
        if (FailConnectTimes > 0)
        {
            FailConnectTimes--;
            throw ConnectException ?? new IOException("连接失败");
        }

        IsConnectedValue = true;
    }

    public void Disconnect()
    {
        DisconnectCount++;
        IsConnectedValue = false;
    }

    public bool IsConnected => IsConnectedValue;

    public bool[] ReadCoils(byte slaveId, ushort start, ushort count)
        => Track(() => new bool[count]);

    public bool[] ReadDiscreteInputs(byte slaveId, ushort start, ushort count)
        => Track(() => new bool[count]);

    // 读保持寄存器时在请求线程上执行的钩子
    public Action? OnRead;

    public ushort[] ReadHoldingRegisters(byte slaveId, ushort start, ushort count, int blockRegisters = 0)
    {
        LastHoldingRead = (slaveId, start, count, blockRegisters);
        OnRead?.Invoke();
        return Track(() =>
        {
            if (FailReadHoldingTimes > 0)
            {
                FailReadHoldingTimes--;
                throw ReadHoldingException ?? new IOException("连接已断开");
            }

            return HoldingRegisterResults.Count > 0 ? HoldingRegisterResults.Dequeue() : new ushort[count];
        });
    }

    public ushort[] ReadInputRegisters(byte slaveId, ushort start, ushort count, int blockRegisters = 0)
    {
        LastInputRead = (slaveId, start, count, blockRegisters);
        return Track(() => InputRegisterResults.Count > 0 ? InputRegisterResults.Dequeue() : new ushort[count]);
    }

    public (byte SlaveId, ushort Start, bool Value) LastSingleCoilWrite;

    public void WriteSingleCoil(byte slaveId, ushort start, bool value)
    {
        LastSingleCoilWrite = (slaveId, start, value);
        Track(() => { });
    }

    public void WriteMultipleCoils(byte slaveId, ushort start, bool[] values)
    {
        LastMultipleCoilWrite = (slaveId, start, values);
        Track(() => { });
    }

    public void WriteSingleRegister(byte slaveId, ushort start, ushort value)
    {
        LastSingleWrite = (slaveId, start, value);
        Track(() => { });
    }

    public void WriteMultipleRegisters(byte slaveId, ushort start, ushort[] values, int blockRegisters = 0)
    {
        LastHoldingWrite = (slaveId, start, values.ToArray(), blockRegisters);
        Track(() => { });
    }

    public void Dispose()
    {
        DisposeCount++;
    }

    private T Track<T>(Func<T> operation)
    {
        TotalOperations++;
        var current = Interlocked.Increment(ref concurrent);
        MaxConcurrent = Math.Max(MaxConcurrent, current);
        try
        {
            if (OperationDelayMilliseconds > 0)
            {
                Thread.Sleep(OperationDelayMilliseconds);
            }

            return operation();
        }
        finally
        {
            Interlocked.Decrement(ref concurrent);
        }
    }

    private void Track(Action operation)
    {
        TotalOperations++;
        if (FailWriteTimes > 0)
        {
            FailWriteTimes--;
            throw WriteException ?? new IOException("连接已断开");
        }

        var current = Interlocked.Increment(ref concurrent);
        MaxConcurrent = Math.Max(MaxConcurrent, current);
        try
        {
            if (OperationDelayMilliseconds > 0)
            {
                Thread.Sleep(OperationDelayMilliseconds);
            }

            operation();
        }
        finally
        {
            Interlocked.Decrement(ref concurrent);
        }
    }
}
