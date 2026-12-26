using System.Diagnostics;
using System.Runtime.InteropServices;
using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Logging;
using FluentModbus;
using Microsoft.Extensions.Logging;

namespace DevicePoller.Core.Client;

/// <summary>
/// 日志装饰器：为任意 IProtocolClient 追加应用层通讯日志
/// 记录语义：功能码、从站、地址、数量、耗时、值（hex 可选）；成功操作为 Debug，失败为 Warning 并按键限流
/// </summary>
public sealed class LoggingProtocolClient : IProtocolClient
{
    #region 字段与构造

    private readonly IProtocolClient _inner;
    private readonly ILogger _logger;
    private readonly bool _hexEnabled;
    private readonly string _connectionName;
    private readonly CommunicationTraceHub? _traceHub;
    private readonly LogRateLimiter _failureLimiter = new();

    public LoggingProtocolClient(
        IProtocolClient inner,
        ILogger logger,
        bool hexEnabled = false,
        string? connectionName = null,
        CommunicationTraceHub? traceHub = null)
    {
        _traceHub = traceHub;
        _inner = inner;
        _logger = logger;
        _hexEnabled = hexEnabled;
        _connectionName = connectionName ?? string.Empty;
    }

    #endregion

    #region 连接管理

    public bool IsConnected => _inner.IsConnected;

    public void Connect()
    {
        var stopwatch = Stopwatch.StartNew();
        try
        {
            _inner.Connect();
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            if (_failureLimiter.ShouldLog(FailureKey("连接", ex)))
            {
                _logger.LogWarning(ex, "连接失败 连接={Connection} 耗时={ElapsedMs}ms", _connectionName, stopwatch.ElapsedMilliseconds);
            }

            throw;
        }

        stopwatch.Stop();
        _logger.LogInformation("建立连接 连接={Connection} 耗时={ElapsedMs}ms", _connectionName, stopwatch.ElapsedMilliseconds);
    }

    public void Disconnect()
    {
        _inner.Disconnect();
        _logger.LogInformation("断开连接 连接={Connection}", _connectionName);
    }

    #endregion

    #region 数据读写

    public bool[] ReadCoils(byte slaveId, ushort start, ushort count)
        => LogRead("线圈", 1, () => _inner.ReadCoils(slaveId, start, count), BuildHex, slaveId, start, count);

    public bool[] ReadDiscreteInputs(byte slaveId, ushort start, ushort count)
        => LogRead("离散输入", 2, () => _inner.ReadDiscreteInputs(slaveId, start, count), BuildHex, slaveId, start, count);

    public ushort[] ReadHoldingRegisters(byte slaveId, ushort start, ushort count, int blockRegisters = 0)
        => LogRead("保持寄存器", 3, () => _inner.ReadHoldingRegisters(slaveId, start, count, blockRegisters), BuildHex, slaveId, start, count);

    public ushort[] ReadInputRegisters(byte slaveId, ushort start, ushort count, int blockRegisters = 0)
        => LogRead("输入寄存器", 4, () => _inner.ReadInputRegisters(slaveId, start, count, blockRegisters), BuildHex, slaveId, start, count);

    public void WriteSingleCoil(byte slaveId, ushort start, bool value)
        => LogWrite("单个线圈", 5, () => _inner.WriteSingleCoil(slaveId, start, value), slaveId, start, 1, value);

    public void WriteMultipleCoils(byte slaveId, ushort start, bool[] values)
        => LogWrite("多个线圈", 15, () => _inner.WriteMultipleCoils(slaveId, start, values), slaveId, start, values.Length, null);

    public void WriteSingleRegister(byte slaveId, ushort start, ushort value)
        => LogWrite("单个寄存器", 6, () => _inner.WriteSingleRegister(slaveId, start, value), slaveId, start, 1, value);

    public void WriteMultipleRegisters(byte slaveId, ushort start, ushort[] values, int blockRegisters = 0)
        => LogWrite("多个寄存器", 16, () => _inner.WriteMultipleRegisters(slaveId, start, values, blockRegisters), slaveId, start, values.Length, null);

    #endregion

    #region 私有辅助

    public void Dispose() => _inner.Dispose();

    private T LogRead<T>(string area, byte function, Func<T> read, Func<T, string> hexBuilder, byte slaveId, ushort start, ushort count)
    {
        using var capture = BeginCapture();
        var stopwatch = Stopwatch.StartNew();
        T result;
        try
        {
            result = read();
        }
        catch (Exception ex)
        {
            LogFailure($"读{area}", ex, stopwatch, slaveId, start, count);
            Trace(function, slaveId, start, count, stopwatch, ex, capture);
            throw;
        }

        stopwatch.Stop();
        Trace(function, slaveId, start, count, stopwatch, null, capture);
        _logger.LogDebug("读{Area} 连接={Connection} 从站={SlaveId} 地址={Start} 数量={Count} 耗时={ElapsedMs}ms{Hex}",
            area, _connectionName, slaveId, start, count, stopwatch.ElapsedMilliseconds, hexBuilder(result));
        return result;
    }

    private void LogWrite(string area, byte function, Action write, byte slaveId, ushort start, int count, object? value)
    {
        using var capture = BeginCapture();
        var stopwatch = Stopwatch.StartNew();
        try
        {
            write();
        }
        catch (Exception ex)
        {
            LogFailure($"写{area}", ex, stopwatch, slaveId, start, count);
            Trace(function, slaveId, start, count, stopwatch, ex, capture);
            throw;
        }

        stopwatch.Stop();
        Trace(function, slaveId, start, count, stopwatch, null, capture);
        if (value is null)
        {
            _logger.LogDebug("写{Area} 连接={Connection} 从站={SlaveId} 地址={Start} 数量={Count} 耗时={ElapsedMs}ms",
                area, _connectionName, slaveId, start, count, stopwatch.ElapsedMilliseconds);
        }
        else
        {
            _logger.LogDebug("写{Area} 连接={Connection} 从站={SlaveId} 地址={Start} 值={Value} 耗时={ElapsedMs}ms",
                area, _connectionName, slaveId, start, value, stopwatch.ElapsedMilliseconds);
        }
    }

    // 失败按（操作 + 异常类型 + 消息）限流，避免高频轮询下同一故障每周期刷屏；异常原样上抛由调用方处理
    private void LogFailure(string operation, Exception ex, Stopwatch stopwatch, byte slaveId, ushort start, int count)
    {
        stopwatch.Stop();
        if (_failureLimiter.ShouldLog(FailureKey(operation, ex)))
        {
            _logger.LogWarning(ex, "{Operation}失败 连接={Connection} 从站={SlaveId} 地址={Start} 数量={Count} 耗时={ElapsedMs}ms",
                operation, _connectionName, slaveId, start, count, stopwatch.ElapsedMilliseconds);
        }
    }

    private bool IsTracing => _traceHub?.IsActive(_connectionName) == true;

    private FrameCapture? BeginCapture() => IsTracing ? FrameCapture.Begin() : null;

    // 通讯记录不受日志等级与限流影响，仅在界面订阅时产生
    private void Trace(byte function, byte slaveId, ushort start, int count, Stopwatch stopwatch, Exception? error, FrameCapture? capture)
    {
        if (IsTracing)
        {
            _traceHub!.Publish(new CommunicationRecord(
                DateTimeOffset.Now,
                _connectionName,
                slaveId,
                function,
                start,
                count,
                stopwatch.ElapsedMilliseconds,
                error?.Message,
                error is ModbusException modbus ? (int)modbus.ExceptionCode : null,
                capture?.Sent,
                capture?.Received));
        }
    }

    private static string FailureKey(string operation, Exception ex)
        => $"{operation}|{ex.GetType().Name}|{ex.Message}";

    // 值数组按机器字节序转 hex；原始报文级 hex 需传输层钩子（FluentModbus 未暴露，见 PRD FR-104）
    private string BuildHex(bool[] values)
        => _hexEnabled ? " hex=" + Convert.ToHexString(MemoryMarshal.AsBytes(values.AsSpan())) : string.Empty;

    private string BuildHex(ushort[] values)
        => _hexEnabled ? " hex=" + Convert.ToHexString(MemoryMarshal.AsBytes(values.AsSpan())) : string.Empty;

    #endregion
}