using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Modbus;

namespace DevicePoller.Core.Client;

/// <summary>
/// IProtocolClient 的异步门面与 Hsl 风格类型化读写扩展（C# 14 extension 语法）
/// </summary>
/// <remarks>
/// 通用约定：
/// - <paramref name="slaveId"/>：从站地址（RTU 站点号，TCP 下为 Unit Id）
/// - start/address：起始地址（0 基）；count 表示元素个数（线圈/离散输入为位数，寄存器区为类型个数）
/// - 类型化读取默认读保持寄存器区（4xxxx），可通过 area 指定为输入寄存器区（3xxxx，只读）
/// - 多寄存器类型按大端（ABCD）解码/编码，字/字节排列方式由协议客户端实现层重排，上层无感知
/// - cancellationToken 仅能取消排队等待，无法中断进行中的同步 IO（由连接超时兜底）
/// - 操作串行化与断线自动重连由 ResilientProtocolClient 包装层保证，本扩展不感知
/// </remarks>
public static class ProtocolClientExtensions
{
    extension(IProtocolClient client)
    {
        #region 连接管理

        /// <summary>异步建立连接（同步连接逻辑在线程池执行）</summary>
        public Task ConnectAsync(CancellationToken cancellationToken = default)
            => Task.Run(client.Connect, cancellationToken);

        /// <summary>异步断开连接（同步断开逻辑在线程池执行）</summary>
        public Task DisconnectAsync(CancellationToken cancellationToken = default)
            => Task.Run(client.Disconnect, cancellationToken);

        #endregion

        #region 原始区读写（异步包装）

        /// <summary>读线圈（功能码 01）：返回从 start 开始 count 个线圈的通断状态（可读写开关量区）</summary>
        public Task<bool[]> ReadCoilsAsync(byte slaveId, ushort start, ushort count, CancellationToken cancellationToken = default)
            => Task.Run(() => client.ReadCoils(slaveId, start, count), cancellationToken);

        /// <summary>读离散输入（功能码 02）：返回从 start 开始 count 个输入点的通断状态（只读开关量区）</summary>
        public Task<bool[]> ReadDiscreteInputsAsync(byte slaveId, ushort start, ushort count, CancellationToken cancellationToken = default)
            => Task.Run(() => client.ReadDiscreteInputs(slaveId, start, count), cancellationToken);

        /// <summary>读保持寄存器（功能码 03）：返回 count 个原始 16 位寄存器值；blockRegisters &gt; 0 时实现层按连接排列方式按块重排，0 返回原始寄存器</summary>
        public Task<ushort[]> ReadHoldingRegistersAsync(byte slaveId, ushort start, ushort count, int blockRegisters = 0, CancellationToken cancellationToken = default)
            => Task.Run(() => client.ReadHoldingRegisters(slaveId, start, count, blockRegisters), cancellationToken);

        /// <summary>读输入寄存器（功能码 04）：返回 count 个原始 16 位寄存器值（只读）；blockRegisters 含义同读保持寄存器</summary>
        public Task<ushort[]> ReadInputRegistersAsync(byte slaveId, ushort start, ushort count, int blockRegisters = 0, CancellationToken cancellationToken = default)
            => Task.Run(() => client.ReadInputRegisters(slaveId, start, count, blockRegisters), cancellationToken);

        /// <summary>写单个线圈（功能码 05）：value 为 true 置位（0xFF00），false 复位（0x0000）</summary>
        public Task WriteSingleCoilAsync(byte slaveId, ushort start, bool value, CancellationToken cancellationToken = default)
            => Task.Run(() => client.WriteSingleCoil(slaveId, start, value), cancellationToken);

        /// <summary>写多个线圈（功能码 15）：按 LSB 在前的协议位序打包写入</summary>
        public Task WriteMultipleCoilsAsync(byte slaveId, ushort start, bool[] values, CancellationToken cancellationToken = default)
            => Task.Run(() => client.WriteMultipleCoils(slaveId, start, values), cancellationToken);

        /// <summary>写单个保持寄存器（功能码 06）：单寄存器无字序问题，字节序由端序选项直接保证</summary>
        public Task WriteSingleRegisterAsync(byte slaveId, ushort start, ushort value, CancellationToken cancellationToken = default)
            => Task.Run(() => client.WriteSingleRegister(slaveId, start, value), cancellationToken);

        /// <summary>写多个保持寄存器（功能码 16）：blockRegisters &gt; 0 时实现层按连接排列方式按块重排后写入，0 按原始寄存器写入</summary>
        public Task WriteMultipleRegistersAsync(byte slaveId, ushort start, ushort[] values, int blockRegisters = 0, CancellationToken cancellationToken = default)
            => Task.Run(() => client.WriteMultipleRegisters(slaveId, start, values, blockRegisters), cancellationToken);

        #endregion

        #region 类型化读取（count 为类型个数，默认保持寄存器区）

        /// <summary>读取单个 16 位有符号整数（占用 1 个寄存器）</summary>
        public Task<short> ReadInt16Async(byte slaveId, ushort address, RegisterArea area = RegisterArea.Holding, CancellationToken cancellationToken = default)
            => ReadSingleAsync(client, slaveId, address, 1, ModbusValueCodec.ToInt16, area, cancellationToken);

        /// <summary>读取连续 count 个 16 位有符号整数（每个占用 1 个寄存器）</summary>
        public Task<short[]> ReadInt16sAsync(byte slaveId, ushort address, ushort count, RegisterArea area = RegisterArea.Holding, CancellationToken cancellationToken = default)
            => ReadArrayAsync(client, slaveId, address, count, 1, ModbusValueCodec.ToInt16s, area, cancellationToken);

        /// <summary>读取单个 16 位无符号整数（占用 1 个寄存器）</summary>
        public Task<ushort> ReadUInt16Async(byte slaveId, ushort address, RegisterArea area = RegisterArea.Holding, CancellationToken cancellationToken = default)
            => ReadSingleAsync(client, slaveId, address, 1, ModbusValueCodec.ToUInt16, area, cancellationToken);

        /// <summary>读取连续 count 个 16 位无符号整数（每个占用 1 个寄存器）</summary>
        public Task<ushort[]> ReadUInt16sAsync(byte slaveId, ushort address, ushort count, RegisterArea area = RegisterArea.Holding, CancellationToken cancellationToken = default)
            => ReadArrayAsync(client, slaveId, address, count, 1, ModbusValueCodec.ToUInt16s, area, cancellationToken);

        /// <summary>读取单个 32 位有符号整数（占用 2 个寄存器，大端组合）</summary>
        public Task<int> ReadInt32Async(byte slaveId, ushort address, RegisterArea area = RegisterArea.Holding, CancellationToken cancellationToken = default)
            => ReadSingleAsync(client, slaveId, address, 2, ModbusValueCodec.ToInt32, area, cancellationToken);

        /// <summary>读取连续 count 个 32 位有符号整数（每个占用 2 个寄存器）</summary>
        public Task<int[]> ReadInt32sAsync(byte slaveId, ushort address, ushort count, RegisterArea area = RegisterArea.Holding, CancellationToken cancellationToken = default)
            => ReadArrayAsync(client, slaveId, address, count, 2, ModbusValueCodec.ToInt32s, area, cancellationToken);

        /// <summary>读取单个 32 位无符号整数（占用 2 个寄存器，大端组合）</summary>
        public Task<uint> ReadUInt32Async(byte slaveId, ushort address, RegisterArea area = RegisterArea.Holding, CancellationToken cancellationToken = default)
            => ReadSingleAsync(client, slaveId, address, 2, ModbusValueCodec.ToUInt32, area, cancellationToken);

        /// <summary>读取连续 count 个 32 位无符号整数（每个占用 2 个寄存器）</summary>
        public Task<uint[]> ReadUInt32sAsync(byte slaveId, ushort address, ushort count, RegisterArea area = RegisterArea.Holding, CancellationToken cancellationToken = default)
            => ReadArrayAsync(client, slaveId, address, count, 2, ModbusValueCodec.ToUInt32s, area, cancellationToken);

        /// <summary>读取单个 64 位有符号整数（占用 4 个寄存器，大端组合）</summary>
        public Task<long> ReadInt64Async(byte slaveId, ushort address, RegisterArea area = RegisterArea.Holding, CancellationToken cancellationToken = default)
            => ReadSingleAsync(client, slaveId, address, 4, ModbusValueCodec.ToInt64, area, cancellationToken);

        /// <summary>读取连续 count 个 64 位有符号整数（每个占用 4 个寄存器）</summary>
        public Task<long[]> ReadInt64sAsync(byte slaveId, ushort address, ushort count, RegisterArea area = RegisterArea.Holding, CancellationToken cancellationToken = default)
            => ReadArrayAsync(client, slaveId, address, count, 4, ModbusValueCodec.ToInt64s, area, cancellationToken);

        /// <summary>读取单个 64 位无符号整数（占用 4 个寄存器，大端组合）</summary>
        public Task<ulong> ReadUInt64Async(byte slaveId, ushort address, RegisterArea area = RegisterArea.Holding, CancellationToken cancellationToken = default)
            => ReadSingleAsync(client, slaveId, address, 4, ModbusValueCodec.ToUInt64, area, cancellationToken);

        /// <summary>读取连续 count 个 64 位无符号整数（每个占用 4 个寄存器）</summary>
        public Task<ulong[]> ReadUInt64sAsync(byte slaveId, ushort address, ushort count, RegisterArea area = RegisterArea.Holding, CancellationToken cancellationToken = default)
            => ReadArrayAsync(client, slaveId, address, count, 4, ModbusValueCodec.ToUInt64s, area, cancellationToken);

        /// <summary>读取单个 32 位浮点数（占用 2 个寄存器，大端组合）</summary>
        public Task<float> ReadFloatAsync(byte slaveId, ushort address, RegisterArea area = RegisterArea.Holding, CancellationToken cancellationToken = default)
            => ReadSingleAsync(client, slaveId, address, 2, ModbusValueCodec.ToFloat32, area, cancellationToken);

        /// <summary>读取连续 count 个 32 位浮点数（每个占用 2 个寄存器）</summary>
        public Task<float[]> ReadFloatsAsync(byte slaveId, ushort address, ushort count, RegisterArea area = RegisterArea.Holding, CancellationToken cancellationToken = default)
            => ReadArrayAsync(client, slaveId, address, count, 2, ModbusValueCodec.ToFloat32s, area, cancellationToken);

        /// <summary>读取单个 64 位浮点数（占用 4 个寄存器，大端组合）</summary>
        public Task<double> ReadDoubleAsync(byte slaveId, ushort address, RegisterArea area = RegisterArea.Holding, CancellationToken cancellationToken = default)
            => ReadSingleAsync(client, slaveId, address, 4, ModbusValueCodec.ToFloat64, area, cancellationToken);

        /// <summary>读取连续 count 个 64 位浮点数（每个占用 4 个寄存器）</summary>
        public Task<double[]> ReadDoublesAsync(byte slaveId, ushort address, ushort count, RegisterArea area = RegisterArea.Holding, CancellationToken cancellationToken = default)
            => ReadArrayAsync(client, slaveId, address, count, 4, ModbusValueCodec.ToFloat64s, area, cancellationToken);

        #endregion

        #region 类型化写入（保持寄存器区）

        /// <summary>写单个 16 位有符号整数（功能码 06，占用 1 个寄存器）</summary>
        public Task WriteInt16Async(byte slaveId, ushort address, short value, CancellationToken cancellationToken = default)
            => client.WriteSingleRegisterAsync(slaveId, address, (ushort)value, cancellationToken);

        /// <summary>写连续多个 16 位有符号整数（功能码 16，每个占用 1 个寄存器）</summary>
        public Task WriteInt16sAsync(byte slaveId, ushort address, short[] values, CancellationToken cancellationToken = default)
            => WriteArrayAsync(client, slaveId, address, values, ModbusValueCodec.FromInt16, 1, cancellationToken);

        /// <summary>写单个 16 位无符号整数（功能码 06，占用 1 个寄存器）</summary>
        public Task WriteUInt16Async(byte slaveId, ushort address, ushort value, CancellationToken cancellationToken = default)
            => client.WriteSingleRegisterAsync(slaveId, address, value, cancellationToken);

        /// <summary>写连续多个 16 位无符号整数（功能码 16，每个占用 1 个寄存器）</summary>
        public Task WriteUInt16sAsync(byte slaveId, ushort address, ushort[] values, CancellationToken cancellationToken = default)
            => client.WriteMultipleRegistersAsync(slaveId, address, values, 1, cancellationToken);

        /// <summary>写单个 32 位有符号整数（功能码 16，拆为 2 个大端寄存器）</summary>
        public Task WriteInt32Async(byte slaveId, ushort address, int value, CancellationToken cancellationToken = default)
            => WriteSingleAsync(client, slaveId, address, value, ModbusValueCodec.FromInt32, cancellationToken);

        /// <summary>写连续 count 个 32 位有符号整数（功能码 16，每个拆为 2 个寄存器）</summary>
        public Task WriteInt32sAsync(byte slaveId, ushort address, int[] values, CancellationToken cancellationToken = default)
            => WriteArrayAsync(client, slaveId, address, values, ModbusValueCodec.FromInt32, 2, cancellationToken);

        /// <summary>写单个 32 位无符号整数（功能码 16，拆为 2 个大端寄存器）</summary>
        public Task WriteUInt32Async(byte slaveId, ushort address, uint value, CancellationToken cancellationToken = default)
            => WriteSingleAsync(client, slaveId, address, value, ModbusValueCodec.FromUInt32, cancellationToken);

        /// <summary>写连续 count 个 32 位无符号整数（功能码 16，每个拆为 2 个寄存器）</summary>
        public Task WriteUInt32sAsync(byte slaveId, ushort address, uint[] values, CancellationToken cancellationToken = default)
            => WriteArrayAsync(client, slaveId, address, values, ModbusValueCodec.FromUInt32, 2, cancellationToken);

        /// <summary>写单个 64 位有符号整数（功能码 16，拆为 4 个大端寄存器）</summary>
        public Task WriteInt64Async(byte slaveId, ushort address, long value, CancellationToken cancellationToken = default)
            => WriteSingleAsync(client, slaveId, address, value, ModbusValueCodec.FromInt64, cancellationToken);

        /// <summary>写连续 count 个 64 位有符号整数（功能码 16，每个拆为 4 个寄存器）</summary>
        public Task WriteInt64sAsync(byte slaveId, ushort address, long[] values, CancellationToken cancellationToken = default)
            => WriteArrayAsync(client, slaveId, address, values, ModbusValueCodec.FromInt64, 4, cancellationToken);

        /// <summary>写单个 64 位无符号整数（功能码 16，拆为 4 个大端寄存器）</summary>
        public Task WriteUInt64Async(byte slaveId, ushort address, ulong value, CancellationToken cancellationToken = default)
            => WriteSingleAsync(client, slaveId, address, value, ModbusValueCodec.FromUInt64, cancellationToken);

        /// <summary>写连续 count 个 64 位无符号整数（功能码 16，每个拆为 4 个寄存器）</summary>
        public Task WriteUInt64sAsync(byte slaveId, ushort address, ulong[] values, CancellationToken cancellationToken = default)
            => WriteArrayAsync(client, slaveId, address, values, ModbusValueCodec.FromUInt64, 4, cancellationToken);

        /// <summary>写单个 32 位浮点数（功能码 16，拆为 2 个大端寄存器）</summary>
        public Task WriteFloatAsync(byte slaveId, ushort address, float value, CancellationToken cancellationToken = default)
            => WriteSingleAsync(client, slaveId, address, value, ModbusValueCodec.FromFloat32, cancellationToken);

        /// <summary>写连续 count 个 32 位浮点数（功能码 16，每个拆为 2 个寄存器）</summary>
        public Task WriteFloatsAsync(byte slaveId, ushort address, float[] values, CancellationToken cancellationToken = default)
            => WriteArrayAsync(client, slaveId, address, values, ModbusValueCodec.FromFloat32, 2, cancellationToken);

        /// <summary>写单个 64 位浮点数（功能码 16，拆为 4 个大端寄存器）</summary>
        public Task WriteDoubleAsync(byte slaveId, ushort address, double value, CancellationToken cancellationToken = default)
            => WriteSingleAsync(client, slaveId, address, value, ModbusValueCodec.FromFloat64, cancellationToken);

        /// <summary>写连续 count 个 64 位浮点数（功能码 16，每个拆为 4 个寄存器）</summary>
        public Task WriteDoublesAsync(byte slaveId, ushort address, double[] values, CancellationToken cancellationToken = default)
            => WriteArrayAsync(client, slaveId, address, values, ModbusValueCodec.FromFloat64, 4, cancellationToken);

        #endregion

        #region 按数据类型分发（供写面板等动态场景使用）

        /// <summary>
        /// 按数据类型分发寄存器写入：单值走单写（16 位为功能码 06），多值走批量写
        /// values 必须是与 dataType 对应的类型数组（如 Int32 对应 int[]），否则抛出 ArgumentOutOfRangeException
        /// </summary>
        public Task WriteRegistersAsync(byte slaveId, ushort address, Array values, RegisterDataType dataType, CancellationToken cancellationToken = default)
            => dataType switch
            {
                RegisterDataType.Int16 when values is short[] v => v.Length == 1 ? client.WriteInt16Async(slaveId, address, v[0], cancellationToken) : client.WriteInt16sAsync(slaveId, address, v, cancellationToken),
                RegisterDataType.UInt16 when values is ushort[] v => v.Length == 1 ? client.WriteUInt16Async(slaveId, address, v[0], cancellationToken) : client.WriteUInt16sAsync(slaveId, address, v, cancellationToken),
                RegisterDataType.Int32 when values is int[] v => v.Length == 1 ? client.WriteInt32Async(slaveId, address, v[0], cancellationToken) : client.WriteInt32sAsync(slaveId, address, v, cancellationToken),
                RegisterDataType.UInt32 when values is uint[] v => v.Length == 1 ? client.WriteUInt32Async(slaveId, address, v[0], cancellationToken) : client.WriteUInt32sAsync(slaveId, address, v, cancellationToken),
                RegisterDataType.Int64 when values is long[] v => v.Length == 1 ? client.WriteInt64Async(slaveId, address, v[0], cancellationToken) : client.WriteInt64sAsync(slaveId, address, v, cancellationToken),
                RegisterDataType.UInt64 when values is ulong[] v => v.Length == 1 ? client.WriteUInt64Async(slaveId, address, v[0], cancellationToken) : client.WriteUInt64sAsync(slaveId, address, v, cancellationToken),
                RegisterDataType.Float32 when values is float[] v => v.Length == 1 ? client.WriteFloatAsync(slaveId, address, v[0], cancellationToken) : client.WriteFloatsAsync(slaveId, address, v, cancellationToken),
                RegisterDataType.Float64 when values is double[] v => v.Length == 1 ? client.WriteDoubleAsync(slaveId, address, v[0], cancellationToken) : client.WriteDoublesAsync(slaveId, address, v, cancellationToken),
                _ => throw new ArgumentOutOfRangeException(nameof(dataType), dataType, "数据类型与值数组不匹配"),
            };

        #endregion
    }

    #region 私有辅助（非扩展成员）

    /// <summary>读取单个多寄存器值并解码：按区路由 + 寄存器数换算 + 大端解码</summary>
    private static async Task<T> ReadSingleAsync<T>(IProtocolClient client, byte slaveId, ushort address, int wordsPerValue, Func<ReadOnlySpan<ushort>, T> decode, RegisterArea area, CancellationToken cancellationToken)
    {
        var registers = area == RegisterArea.Input
            ? await client.ReadInputRegistersAsync(slaveId, address, (ushort)wordsPerValue, wordsPerValue, cancellationToken)
            : await client.ReadHoldingRegistersAsync(slaveId, address, (ushort)wordsPerValue, wordsPerValue, cancellationToken);
        return decode(registers);
    }

    /// <summary>读取连续多寄存器值数组并解码：count 换算为寄存器数，按块重排后逐块解码</summary>
    private static async Task<T[]> ReadArrayAsync<T>(IProtocolClient client, byte slaveId, ushort address, ushort count, int wordsPerValue, Func<ReadOnlySpan<ushort>, T[]> decode, RegisterArea area, CancellationToken cancellationToken)
    {
        var registers = area == RegisterArea.Input
            ? await client.ReadInputRegistersAsync(slaveId, address, (ushort)(count * wordsPerValue), wordsPerValue, cancellationToken)
            : await client.ReadHoldingRegistersAsync(slaveId, address, (ushort)(count * wordsPerValue), wordsPerValue, cancellationToken);
        return decode(registers);
    }

    /// <summary>编码单值并写入：寄存器块大小即编码后寄存器数，由实现层按排列方式重排</summary>
    private static Task WriteSingleAsync<T>(IProtocolClient client, byte slaveId, ushort address, T value, Func<T, ushort[]> encode, CancellationToken cancellationToken)
    {
        var registers = encode(value);
        return client.WriteMultipleRegistersAsync(slaveId, address, registers, registers.Length, cancellationToken);
    }

    /// <summary>编码值数组并批量写入：逐值编码后拼接，按 wordsPerValue 分块重排</summary>
    private static Task WriteArrayAsync<T>(IProtocolClient client, byte slaveId, ushort address, T[] values, Func<T, ushort[]> encode, int wordsPerValue, CancellationToken cancellationToken)
    {
        var registers = values.SelectMany(encode).ToArray();
        return client.WriteMultipleRegistersAsync(slaveId, address, registers, wordsPerValue, cancellationToken);
    }

    #endregion
}
