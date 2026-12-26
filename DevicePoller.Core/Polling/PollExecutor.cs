using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Client;
using DevicePoller.Core.Modbus;

namespace DevicePoller.Core.Polling;

/// <summary>
/// 按合并规划读取一轮点位，结果按输入顺序逐点给出。合并块被从站拒绝（异常码）时退回逐点读取，
/// 并记住该块，之后直接逐点读；一个实例对应一次轮询会话
/// </summary>
public sealed class PollExecutor
{
    #region 字段与构造

    private readonly RegisterWordOrder _wordOrder;
    private readonly PollReadOptions _options;
    private readonly HashSet<(byte, ModbusFunctionCode, ushort, ushort)> _rejectedBlocks = [];

    public PollExecutor(RegisterWordOrder wordOrder, PollReadOptions options)
    {
        _wordOrder = wordOrder;
        _options = options;
    }

    #endregion

    #region 读取

    public async Task<IReadOnlyList<PollResult<TPoint, PointValue>>> ReadAsync<TPoint>(
        IProtocolClient client,
        TPoint[] points,
        Func<TPoint, PollPointSpec> specOf,
        CancellationToken cancellationToken)
    {
        var specs = Array.ConvertAll(points, point => specOf(point));
        var blocks = PollPlanner.Plan(specs, _options);
        var blockResults = await PollingLoop.RunCycleAsync(
            client,
            blocks.ToArray(),
            block => block.SlaveId,
            (activeClient, block) => ReadBlockAsync(activeClient, block, specs, cancellationToken),
            cancellationToken);

        var results = new PollResult<TPoint, PointValue>[points.Length];
        foreach (var blockResult in blockResults)
        {
            var indexes = blockResult.Point.PointIndexes;
            for (var i = 0; i < indexes.Count; i++)
            {
                var index = indexes[i];
                var (value, error) = blockResult.Error is { } blockError ? (null, blockError) : blockResult.Value![i];
                results[index] = new PollResult<TPoint, PointValue>(points[index], value, error);
            }
        }

        return results;
    }

    #endregion

    #region 私有辅助

    // 返回值与 block.PointIndexes 一一对应；超时与通道错误向外抛，由轮询策略处理
    private async Task<(PointValue? Value, Exception? Error)[]> ReadBlockAsync(
        IProtocolClient client,
        ReadBlock block,
        PollPointSpec[] specs,
        CancellationToken cancellationToken)
    {
        var key = (block.SlaveId, block.FunctionCode, block.Start, block.Count);
        var indexes = block.PointIndexes;
        if (indexes.Count == 1)
        {
            return await ReadWholeAsync(client, block, specs);
        }

        if (!_rejectedBlocks.Contains(key))
        {
            try
            {
                return await ReadWholeAsync(client, block, specs);
            }
            catch (Exception ex) when (CommunicationFailure.Classify(ex) == CommunicationFailureKind.Protocol)
            {
                _rejectedBlocks.Add(key);
            }
        }

        var outcomes = new (PointValue? Value, Exception? Error)[indexes.Count];
        for (var i = 0; i < indexes.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var spec = specs[indexes[i]];
            var single = new ReadBlock(block.SlaveId, block.FunctionCode, spec.Address, (ushort)spec.Width, [indexes[i]]);
            try
            {
                outcomes[i] = (await ReadWholeAsync(client, single, specs))[0];
            }
            catch (Exception ex) when (CommunicationFailure.Classify(ex) == CommunicationFailureKind.Protocol)
            {
                outcomes[i] = (null, ex);
            }
        }

        return outcomes;
    }

    private async Task<(PointValue? Value, Exception? Error)[]> ReadWholeAsync(IProtocolClient client, ReadBlock block, PollPointSpec[] specs)
    {
        bool[] bits = [];
        ushort[] registers = [];
        switch (block.FunctionCode)
        {
            case ModbusFunctionCode.ReadCoils:
                bits = await client.ReadCoilsAsync(block.SlaveId, block.Start, block.Count);
                break;
            case ModbusFunctionCode.ReadDiscreteInputs:
                bits = await client.ReadDiscreteInputsAsync(block.SlaveId, block.Start, block.Count);
                break;
            case ModbusFunctionCode.ReadInputRegisters:
                registers = await client.ReadInputRegistersAsync(block.SlaveId, block.Start, block.Count);
                break;
            default:
                registers = await client.ReadHoldingRegistersAsync(block.SlaveId, block.Start, block.Count);
                break;
        }

        var values = new (PointValue? Value, Exception? Error)[block.PointIndexes.Count];
        for (var i = 0; i < values.Length; i++)
        {
            var spec = specs[block.PointIndexes[i]];
            var offset = spec.Address - block.Start;
            values[i] = (spec.IsBit
                ? new PointValue(bits[offset], [])
                : new PointValue(false, RestoreWordOrder(registers.AsSpan(offset, spec.Width).ToArray())), null);
        }

        return values;
    }

    // 整块读取时不分块重排，这里按点位宽度还原 CDAB / DCBA；BADC 已由字序层处理，不能重复交换
    private ushort[] RestoreWordOrder(ushort[] registers)
        => _wordOrder is RegisterWordOrder.CDAB or RegisterWordOrder.DCBA
            ? RegisterWordOrderCodec.Apply(_wordOrder, registers, registers.Length)
            : registers;

    #endregion
}
