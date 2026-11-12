namespace DevicePoller.Core.Abstractions;

/// <summary>
/// 协议中立客户端 SPI：Modbus 是首个实现，S7/MC/Fins 等后续经此接入
/// </summary>
/// <remarks>
/// FluentModbus 提供同步阻塞 IO，本接口为同步语义且实现不保证线程安全；
/// 上层应通过 <see cref="DevicePoller.Core.Client.ResilientProtocolClient"/> 包装获得操作串行化、
/// 惰性连接与断线自动重连，并通过 <see cref="DevicePoller.Core.Client.ProtocolClientExtensions"/>
/// 的 Async 门面在线程池调用，禁止在 UI 线程直接调用本接口的同步方法
/// </remarks>
public interface IProtocolClient : IDisposable
{
    /// <summary>建立连接</summary>
    void Connect();

    /// <summary>断开连接</summary>
    void Disconnect();

    /// <summary>当前是否已连接</summary>
    bool IsConnected { get; }

    /// <summary>读线圈（功能码 01）</summary>
    bool[] ReadCoils(byte slaveId, ushort start, ushort count);

    /// <summary>读离散输入（功能码 02）</summary>
    bool[] ReadDiscreteInputs(byte slaveId, ushort start, ushort count);

    /// <summary>读保持寄存器（功能码 03）</summary>
    /// <remarks>blockRegisters &gt; 0 时实现层按连接的排列方式重排（按块处理）；0 表示原始寄存器</remarks>
    ushort[] ReadHoldingRegisters(byte slaveId, ushort start, ushort count, int blockRegisters = 0);

    /// <summary>读输入寄存器（功能码 04）</summary>
    /// <remarks>blockRegisters &gt; 0 时实现层按连接的排列方式重排（按块处理）；0 表示原始寄存器</remarks>
    ushort[] ReadInputRegisters(byte slaveId, ushort start, ushort count, int blockRegisters = 0);

    /// <summary>写单个线圈（功能码 05）</summary>
    void WriteSingleCoil(byte slaveId, ushort start, bool value);

    /// <summary>写多个线圈（功能码 15）</summary>
    void WriteMultipleCoils(byte slaveId, ushort start, bool[] values);

    /// <summary>写单个保持寄存器（功能码 06）</summary>
    void WriteSingleRegister(byte slaveId, ushort start, ushort value);

    /// <summary>写多个保持寄存器（功能码 16）</summary>
    /// <remarks>blockRegisters &gt; 0 时实现层按连接的排列方式重排（按块处理）；0 表示原始寄存器</remarks>
    void WriteMultipleRegisters(byte slaveId, ushort start, ushort[] values, int blockRegisters = 0);
}
