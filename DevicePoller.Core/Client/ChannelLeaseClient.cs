using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Modbus;

namespace DevicePoller.Core.Client;

/// <summary>
/// 共享通道上的单个连接视图：连接即租用通道，断开即归还；请求在通道锁内套用本连接的超时后执行。
/// 本连接遇到超时或通道错误后，断开时会复位底层传输，使上层的断线重连对共享通道同样有效
/// </summary>
public sealed class ChannelLeaseClient : IProtocolClient
{
    #region 字段与生命周期

    private readonly SharedChannelRegistry _registry;
    private readonly ModbusConnectionSettings _settings;
    private readonly string _holder;
    private readonly Func<ModbusConnectionSettings, IProtocolClient> _createTransport;
    private SharedChannelRegistry.Channel? _channel;
    private bool _faulted;

    public ChannelLeaseClient(
        SharedChannelRegistry registry,
        ModbusConnectionSettings settings,
        string holder,
        Func<ModbusConnectionSettings, IProtocolClient> createTransport)
    {
        _registry = registry;
        _settings = settings;
        _holder = holder;
        _createTransport = createTransport;
    }

    public void Dispose() => Disconnect();

    #endregion

    #region 连接管理

    public bool IsConnected => _channel is { } channel && channel.Transport.IsConnected;

    public void Connect()
    {
        _channel ??= _registry.Acquire(_settings, _holder, _createTransport);
        try
        {
            Execute(static _ => true);
        }
        catch
        {
            Disconnect();
            throw;
        }
    }

    public void Disconnect()
    {
        var channel = _channel;
        if (channel is null)
        {
            return;
        }

        _channel = null;
        try
        {
            if (_faulted)
            {
                _faulted = false;
                channel.Gate.Wait();
                try
                {
                    channel.Transport.Disconnect();
                }
                finally
                {
                    channel.Gate.Release();
                }
            }
        }
        finally
        {
            _registry.Release(channel, _holder);
        }
    }

    #endregion

    #region 数据读写

    public bool[] ReadCoils(byte slaveId, ushort start, ushort count)
        => Execute(transport => transport.ReadCoils(slaveId, start, count));

    public bool[] ReadDiscreteInputs(byte slaveId, ushort start, ushort count)
        => Execute(transport => transport.ReadDiscreteInputs(slaveId, start, count));

    public ushort[] ReadHoldingRegisters(byte slaveId, ushort start, ushort count, int blockRegisters = 0)
        => Execute(transport => transport.ReadHoldingRegisters(slaveId, start, count, blockRegisters));

    public ushort[] ReadInputRegisters(byte slaveId, ushort start, ushort count, int blockRegisters = 0)
        => Execute(transport => transport.ReadInputRegisters(slaveId, start, count, blockRegisters));

    public void WriteSingleCoil(byte slaveId, ushort start, bool value)
        => Execute(transport => { transport.WriteSingleCoil(slaveId, start, value); return true; });

    public void WriteMultipleCoils(byte slaveId, ushort start, bool[] values)
        => Execute(transport => { transport.WriteMultipleCoils(slaveId, start, values); return true; });

    public void WriteSingleRegister(byte slaveId, ushort start, ushort value)
        => Execute(transport => { transport.WriteSingleRegister(slaveId, start, value); return true; });

    public void WriteMultipleRegisters(byte slaveId, ushort start, ushort[] values, int blockRegisters = 0)
        => Execute(transport => { transport.WriteMultipleRegisters(slaveId, start, values, blockRegisters); return true; });

    #endregion

    #region 私有辅助

    private T Execute<T>(Func<IProtocolClient, T> operation)
    {
        var channel = _channel ?? throw new InvalidOperationException("未建立连接，请先调用 Connect");
        channel.Gate.Wait();
        try
        {
            var transport = channel.Transport;
            if (transport is ITimeoutAdjustable adjustable)
            {
                adjustable.TimeoutMilliseconds = _settings.TimeoutMilliseconds;
            }

            // 其它使用者可能刚复位过传输
            if (!transport.IsConnected)
            {
                transport.Connect();
            }

            return operation(transport);
        }
        catch (Exception ex) when (CommunicationFailure.Classify(ex) is CommunicationFailureKind.Timeout or CommunicationFailureKind.Channel)
        {
            _faulted = true;
            throw;
        }
        finally
        {
            channel.Gate.Release();
        }
    }

    #endregion
}
