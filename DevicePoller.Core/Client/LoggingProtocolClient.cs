using System.Diagnostics;
using System.Runtime.InteropServices;
using DevicePoller.Core.Abstractions;
using Microsoft.Extensions.Logging;

namespace DevicePoller.Core.Client;

/// <summary>
/// 日志装饰器：为任意 IProtocolClient 追加应用层通讯日志
/// 记录语义：功能码、从站、地址、数量、耗时、值（hex 可选）
/// </summary>
public sealed class LoggingProtocolClient : IProtocolClient
{
    #region 字段与构造

    private readonly IProtocolClient _inner;
    private readonly ILogger _logger;
    private readonly bool _hexEnabled;

    public LoggingProtocolClient(IProtocolClient inner, ILogger logger, bool hexEnabled = false)
    {
        _inner = inner;
        _logger = logger;
        _hexEnabled = hexEnabled;
    }

    #endregion

    #region 连接管理

    public bool IsConnected => _inner.IsConnected;

    public void Connect()
    {
        var stopwatch = Stopwatch.StartNew();
        _inner.Connect();
        stopwatch.Stop();
        _logger.LogInformation("连接成功（耗时 {ElapsedMs}ms）", stopwatch.ElapsedMilliseconds);
    }

    public void Disconnect()
    {
        _inner.Disconnect();
        _logger.LogInformation("连接已断开");
    }

    #endregion

    #region 数据读写

    public bool[] ReadCoils(byte slaveId, ushort start, ushort count)
        => LogRead("线圈", () => _inner.ReadCoils(slaveId, start, count), slaveId, start, count);

    public bool[] ReadDiscreteInputs(byte slaveId, ushort start, ushort count)
        => LogRead("离散输入", () => _inner.ReadDiscreteInputs(slaveId, start, count), slaveId, start, count);

    public ushort[] ReadHoldingRegisters(byte slaveId, ushort start, ushort count, int blockRegisters = 0)
        => LogRead("保持寄存器", () => _inner.ReadHoldingRegisters(slaveId, start, count, blockRegisters), slaveId, start, count);

    public ushort[] ReadInputRegisters(byte slaveId, ushort start, ushort count, int blockRegisters = 0)
        => LogRead("输入寄存器", () => _inner.ReadInputRegisters(slaveId, start, count, blockRegisters), slaveId, start, count);

    public void WriteSingleCoil(byte slaveId, ushort start, bool value)
    {
        var stopwatch = Stopwatch.StartNew();
        _inner.WriteSingleCoil(slaveId, start, value);
        stopwatch.Stop();
        _logger.LogInformation("写单个线圈 从站={SlaveId} 地址={Start} 值={Value} 耗时={ElapsedMs}ms",
            slaveId, start, value, stopwatch.ElapsedMilliseconds);
    }

    public void WriteMultipleCoils(byte slaveId, ushort start, bool[] values)
    {
        var stopwatch = Stopwatch.StartNew();
        _inner.WriteMultipleCoils(slaveId, start, values);
        stopwatch.Stop();
        _logger.LogInformation("写多个线圈 从站={SlaveId} 地址={Start} 数量={Count} 耗时={ElapsedMs}ms",
            slaveId, start, values.Length, stopwatch.ElapsedMilliseconds);
    }

    public void WriteSingleRegister(byte slaveId, ushort start, ushort value)
    {
        var stopwatch = Stopwatch.StartNew();
        _inner.WriteSingleRegister(slaveId, start, value);
        stopwatch.Stop();
        _logger.LogInformation("写单个寄存器 从站={SlaveId} 地址={Start} 值={Value} 耗时={ElapsedMs}ms",
            slaveId, start, value, stopwatch.ElapsedMilliseconds);
    }

    public void WriteMultipleRegisters(byte slaveId, ushort start, ushort[] values, int blockRegisters = 0)
    {
        var stopwatch = Stopwatch.StartNew();
        _inner.WriteMultipleRegisters(slaveId, start, values, blockRegisters);
        stopwatch.Stop();
        _logger.LogInformation("写多个寄存器 从站={SlaveId} 地址={Start} 数量={Count} 耗时={ElapsedMs}ms",
            slaveId, start, values.Length, stopwatch.ElapsedMilliseconds);
    }

    #endregion

    #region 私有辅助

    public void Dispose() => _inner.Dispose();

    private bool[] LogRead(string area, Func<bool[]> read, byte slaveId, ushort start, ushort count)
    {
        var stopwatch = Stopwatch.StartNew();
        var result = read();
        stopwatch.Stop();
        _logger.LogInformation("读{Area} 从站={SlaveId} 地址={Start} 数量={Count} 耗时={ElapsedMs}ms{Hex}",
            area, slaveId, start, count, stopwatch.ElapsedMilliseconds, BuildHex(result));
        return result;
    }

    private ushort[] LogRead(string area, Func<ushort[]> read, byte slaveId, ushort start, ushort count)
    {
        var stopwatch = Stopwatch.StartNew();
        var result = read();
        stopwatch.Stop();
        _logger.LogInformation("读{Area} 从站={SlaveId} 地址={Start} 数量={Count} 耗时={ElapsedMs}ms{Hex}",
            area, slaveId, start, count, stopwatch.ElapsedMilliseconds, BuildHex(result));
        return result;
    }

    // 值数组按机器字节序转 hex；原始报文级 hex 需传输层钩子（FluentModbus 未暴露，见 PRD FR-104）
    private string BuildHex(bool[] values)
        => _hexEnabled ? " hex=" + Convert.ToHexString(MemoryMarshal.AsBytes(values.AsSpan())) : string.Empty;

    private string BuildHex(ushort[] values)
        => _hexEnabled ? " hex=" + Convert.ToHexString(MemoryMarshal.AsBytes(values.AsSpan())) : string.Empty;

    #endregion
}
