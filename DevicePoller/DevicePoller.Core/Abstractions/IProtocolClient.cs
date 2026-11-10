using System;

namespace DevicePoller.Core.Abstractions;

/// <summary>
/// 协议中立客户端抽象：Modbus 是首个实现，S7/MC/Fins 等后续经此接入
/// </summary>
/// <remarks>
/// FluentModbus 提供同步阻塞 IO，本接口为同步语义；
/// 调用方（轮询引擎、手动操作）负责在后台线程执行，禁止在 UI 线程直接调用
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
    ushort[] ReadHoldingRegisters(byte slaveId, ushort start, ushort count);

    /// <summary>读输入寄存器（功能码 04）</summary>
    ushort[] ReadInputRegisters(byte slaveId, ushort start, ushort count);

    /// <summary>写单个线圈（功能码 05）</summary>
    void WriteSingleCoil(byte slaveId, ushort start, bool value);

    /// <summary>写多个线圈（功能码 15）</summary>
    void WriteMultipleCoils(byte slaveId, ushort start, bool[] values);

    /// <summary>写单个保持寄存器（功能码 06）</summary>
    void WriteSingleRegister(byte slaveId, ushort start, ushort value);

    /// <summary>写多个保持寄存器（功能码 16）</summary>
    void WriteMultipleRegisters(byte slaveId, ushort start, ushort[] values);
}

