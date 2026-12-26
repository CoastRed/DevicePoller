using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Modbus;

namespace DevicePoller.Core.Client;

/// <summary>
/// 字序装饰器：传输层固定按大端收发，连接各自的排列方式在此应用，同一通道可被不同字序的连接共用。
/// BADC 对每个寄存器交换字节（与分块无关）；CDAB / DCBA 仅在 blockRegisters &gt; 0 时按块重排
/// </summary>
public sealed class WordOrderProtocolClient : IProtocolClient
{
    #region 字段与生命周期

    private readonly IProtocolClient _inner;
    private readonly RegisterWordOrder _order;

    public WordOrderProtocolClient(IProtocolClient inner, RegisterWordOrder order)
    {
        _inner = inner;
        _order = order;
    }

    public void Dispose() => _inner.Dispose();

    #endregion

    #region 连接管理

    public bool IsConnected => _inner.IsConnected;

    public void Connect() => _inner.Connect();

    public void Disconnect() => _inner.Disconnect();

    #endregion

    #region 数据读写

    public bool[] ReadCoils(byte slaveId, ushort start, ushort count)
        => _inner.ReadCoils(slaveId, start, count);

    public bool[] ReadDiscreteInputs(byte slaveId, ushort start, ushort count)
        => _inner.ReadDiscreteInputs(slaveId, start, count);

    public ushort[] ReadHoldingRegisters(byte slaveId, ushort start, ushort count, int blockRegisters = 0)
        => Reorder(_inner.ReadHoldingRegisters(slaveId, start, count), blockRegisters);

    public ushort[] ReadInputRegisters(byte slaveId, ushort start, ushort count, int blockRegisters = 0)
        => Reorder(_inner.ReadInputRegisters(slaveId, start, count), blockRegisters);

    public void WriteSingleCoil(byte slaveId, ushort start, bool value)
        => _inner.WriteSingleCoil(slaveId, start, value);

    public void WriteMultipleCoils(byte slaveId, ushort start, bool[] values)
        => _inner.WriteMultipleCoils(slaveId, start, values);

    public void WriteSingleRegister(byte slaveId, ushort start, ushort value)
        => _inner.WriteSingleRegister(slaveId, start, _order == RegisterWordOrder.BADC ? SwapBytes(value) : value);

    public void WriteMultipleRegisters(byte slaveId, ushort start, ushort[] values, int blockRegisters = 0)
        => _inner.WriteMultipleRegisters(slaveId, start, Reorder(values, blockRegisters));

    #endregion

    #region 私有辅助

    private ushort[] Reorder(ushort[] registers, int blockRegisters)
    {
        if (_order == RegisterWordOrder.BADC)
        {
            return Array.ConvertAll(registers, SwapBytes);
        }

        return blockRegisters > 0 && _order != RegisterWordOrder.ABCD
            ? RegisterWordOrderCodec.Apply(_order, registers, blockRegisters)
            : registers;
    }

    private static ushort SwapBytes(ushort value) => (ushort)((value << 8) | (value >> 8));

    #endregion
}
