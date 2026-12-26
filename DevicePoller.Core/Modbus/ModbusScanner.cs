using System.Runtime.CompilerServices;
using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Client;
using FluentModbus;

namespace DevicePoller.Core.Modbus;

/// <summary>一个从站号的探测结果；ExceptionCode 非空表示在线但以异常码应答</summary>
public readonly record struct SlaveScanStep(byte SlaveId, bool IsOnline, byte? ExceptionCode);

/// <summary>地址扫描中已判定的一段地址</summary>
public readonly record struct AddressScanStep(ushort Start, int Count, bool IsReadable);

/// <summary>扫描无法继续；ReasonKey 为本地化资源键</summary>
public sealed class ScanAbortedException(string reasonKey) : Exception(reasonKey)
{
    public string ReasonKey { get; } = reasonKey;
}

/// <summary>
/// 从站号与地址扫描，只发读请求。client 须是不自动重试的探测客户端，连接由本类按需建立；
/// 超时后丢弃连接重建，避免迟到的应答串到下一次探测
/// </summary>
public sealed class ModbusScanner(IProtocolClient client)
{
    #region 扫描

    private const int MaxRegistersPerRead = 125;
    private const int MaxBitsPerRead = 2000;

    /// <summary>逐个探测从站号：正常应答或异常应答视为在线，超时与网关报告目标缺失视为无设备</summary>
    public async IAsyncEnumerable<SlaveScanStep> ScanSlavesAsync(
        byte first,
        byte last,
        ModbusFunctionCode functionCode,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        for (int slaveId = first; slaveId <= last; slaveId++)
        {
            var (responded, code) = await ProbeAsync((byte)slaveId, functionCode, 0, 1, cancellationToken);
            yield return new SlaveScanStep((byte)slaveId, responded, (byte?)code);
        }
    }

    /// <summary>按地址顺序分块读取 [start, end]，被拒的块对半细分直到单个地址</summary>
    public async IAsyncEnumerable<AddressScanStep> ScanAddressesAsync(
        byte slaveId,
        ModbusFunctionCode functionCode,
        ushort start,
        ushort end,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var blockSize = functionCode is ModbusFunctionCode.ReadCoils or ModbusFunctionCode.ReadDiscreteInputs
            ? MaxBitsPerRead
            : MaxRegistersPerRead;
        var pending = new Stack<(int Start, int Count)>();
        for (int blockStart = start; blockStart <= end; blockStart += blockSize)
        {
            pending.Push((blockStart, Math.Min(blockSize, end - blockStart + 1)));
            while (pending.TryPop(out var block))
            {
                var (responded, code) = await ProbeAsync(slaveId, functionCode, (ushort)block.Start, (ushort)block.Count, cancellationToken);
                if (!responded)
                {
                    // 偶发丢包重试一次，仍无应答就停下，继续扫下去只会逐块超时
                    (responded, code) = await ProbeAsync(slaveId, functionCode, (ushort)block.Start, (ushort)block.Count, cancellationToken);
                    if (!responded)
                    {
                        throw new ScanAbortedException("Scan_NoResponse");
                    }
                }

                if (code == ModbusExceptionCode.IllegalFunction)
                {
                    throw new ScanAbortedException("Scan_IllegalFunction");
                }

                if (code is null || block.Count == 1)
                {
                    yield return new AddressScanStep((ushort)block.Start, block.Count, code is null);
                    continue;
                }

                var half = block.Count / 2;
                pending.Push((block.Start + half, block.Count - half));
                pending.Push((block.Start, half));
            }
        }
    }

    #endregion

    #region 私有辅助

    private async Task<(bool Responded, ModbusExceptionCode? Code)> ProbeAsync(
        byte slaveId,
        ModbusFunctionCode functionCode,
        ushort address,
        ushort count,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!client.IsConnected)
        {
            await client.ConnectAsync(cancellationToken);
        }

        try
        {
            await ReadAsync(slaveId, functionCode, address, count);
            return (true, null);
        }
        catch (ModbusException ex)
        {
            var missing = ex.ExceptionCode
                is ModbusExceptionCode.GatewayPathUnavailable
                or ModbusExceptionCode.GatewayTargetDeviceFailedToRespond;
            return missing ? (false, null) : (true, ex.ExceptionCode);
        }
        catch (Exception ex) when (CommunicationFailure.Classify(ex) is CommunicationFailureKind.Timeout or CommunicationFailureKind.Other)
        {
            await client.DisconnectAsync(CancellationToken.None);
            return (false, null);
        }
    }

    private Task ReadAsync(byte slaveId, ModbusFunctionCode functionCode, ushort address, ushort count) => functionCode switch
    {
        ModbusFunctionCode.ReadCoils => client.ReadCoilsAsync(slaveId, address, count),
        ModbusFunctionCode.ReadDiscreteInputs => client.ReadDiscreteInputsAsync(slaveId, address, count),
        ModbusFunctionCode.ReadInputRegisters => client.ReadInputRegistersAsync(slaveId, address, count),
        ModbusFunctionCode.ReadHoldingRegisters => client.ReadHoldingRegistersAsync(slaveId, address, count),
        _ => throw new ArgumentOutOfRangeException(nameof(functionCode), functionCode, "扫描只允许读功能码"),
    };

    #endregion
}
