using DevicePoller.Core.Client;
using DevicePoller.Core.Modbus;
using DevicePoller.Core.Tests.TestDoubles;
using Xunit;

namespace DevicePoller.Core.Tests.Client;

public sealed class ProtocolClientExtensionsTests
{
    private readonly StubProtocolClient stub = new();

    [Fact]
    public async Task ReadFloatsAsync_按大端解码并按类型个数换算寄存器()
    {
        stub.HoldingRegisterResults.Enqueue([0x42C8, 0x0000]);

        var result = await stub.ReadFloatsAsync(1, 100, 1);

        Assert.Equal(100.0f, result[0]);
        Assert.Equal((byte)1, stub.LastHoldingRead.SlaveId);
        Assert.Equal((ushort)100, stub.LastHoldingRead.Start);
        Assert.Equal((ushort)2, stub.LastHoldingRead.Count);
        Assert.Equal(2, stub.LastHoldingRead.BlockRegisters);
    }

    [Fact]
    public async Task ReadInt16sAsync_单寄存器类型按个数读取()
    {
        stub.HoldingRegisterResults.Enqueue([0xFFFF, 0x0001, 0x7FFF]);

        var result = await stub.ReadInt16sAsync(1, 0, 3);

        Assert.Equal(new short[] { -1, 1, short.MaxValue }, result);
        Assert.Equal((ushort)3, stub.LastHoldingRead.Count);
        Assert.Equal(1, stub.LastHoldingRead.BlockRegisters);
    }

    [Fact]
    public async Task ReadInt32sAsync_按数量换算寄存器数()
    {
        stub.HoldingRegisterResults.Enqueue([0x0001, 0x0002, 0x0003, 0x0004]);

        var result = await stub.ReadInt32sAsync(1, 10, 2);

        Assert.Equal(new[] { 0x00010002, 0x00030004 }, result);
        Assert.Equal((ushort)4, stub.LastHoldingRead.Count);
        Assert.Equal(2, stub.LastHoldingRead.BlockRegisters);
    }

    [Fact]
    public async Task ReadUInt64Async_四个寄存器大端组合()
    {
        stub.HoldingRegisterResults.Enqueue([0x0000, 0x0000, 0xFFFF, 0xFFFF]);

        var result = await stub.ReadUInt64Async(1, 0);

        Assert.Equal(0xFFFFFFFFUL, result);
        Assert.Equal(4, stub.LastHoldingRead.BlockRegisters);
    }

    [Fact]
    public async Task ReadDoubleAsync_按大端解码双精度()
    {
        stub.HoldingRegisterResults.Enqueue([0x3FF8, 0x0000, 0x0000, 0x0000]);

        var result = await stub.ReadDoubleAsync(1, 0);

        Assert.Equal(1.5, result);
    }

    [Fact]
    public async Task WriteFloatAsync_按大端拆分寄存器写入()
    {
        await stub.WriteFloatAsync(1, 100, 100.0f);

        Assert.Equal(new ushort[] { 0x42C8, 0x0000 }, stub.LastHoldingWrite.Values);
        Assert.Equal((ushort)100, stub.LastHoldingWrite.Start);
        Assert.Equal(2, stub.LastHoldingWrite.BlockRegisters);
    }

    [Fact]
    public async Task WriteInt32sAsync_多值按块编码写入()
    {
        await stub.WriteInt32sAsync(1, 10, [1, -1]);

        Assert.Equal(new ushort[] { 0x0000, 0x0001, 0xFFFF, 0xFFFF }, stub.LastHoldingWrite.Values);
        Assert.Equal(2, stub.LastHoldingWrite.BlockRegisters);
    }

    [Fact]
    public async Task WriteInt16Async_单寄存器走单写功能码()
    {
        await stub.WriteInt16Async(1, 200, -1);

        Assert.Equal((byte)1, stub.LastSingleWrite.SlaveId);
        Assert.Equal((ushort)200, stub.LastSingleWrite.Start);
        Assert.Equal((ushort)0xFFFF, stub.LastSingleWrite.Value);
    }

    [Fact]
    public async Task WriteUInt16sAsync_多值按块标记写入()
    {
        await stub.WriteUInt16sAsync(1, 0, [1, 2, 3]);

        Assert.Equal(new ushort[] { 1, 2, 3 }, stub.LastHoldingWrite.Values);
        Assert.Equal(1, stub.LastHoldingWrite.BlockRegisters);
    }

    [Fact]
    public async Task ReadFloatsAsync_可指定输入寄存器区()
    {
        stub.InputRegisterResults.Enqueue([0x42C8, 0x0000]);

        var result = await stub.ReadFloatsAsync(1, 100, 1, RegisterArea.Input);

        Assert.Equal(100.0f, result[0]);
        Assert.Equal((byte)1, stub.LastInputRead.SlaveId);
        Assert.Equal((ushort)100, stub.LastInputRead.Start);
        Assert.Equal((ushort)2, stub.LastInputRead.Count);
        Assert.Equal(2, stub.LastInputRead.BlockRegisters);
    }

    [Fact]
    public async Task WriteRegistersAsync_单值16位走单写功能码()
    {
        await stub.WriteRegistersAsync(1, 10, new ushort[] { 7 }, RegisterDataType.UInt16);

        Assert.Equal((byte)1, stub.LastSingleWrite.SlaveId);
        Assert.Equal((ushort)10, stub.LastSingleWrite.Start);
        Assert.Equal((ushort)7, stub.LastSingleWrite.Value);
    }

    [Fact]
    public async Task WriteRegistersAsync_Float32多值走批量写()
    {
        await stub.WriteRegistersAsync(1, 20, new float[] { 1.5f, 2.5f }, RegisterDataType.Float32);

        Assert.Equal(new ushort[] { 0x3FC0, 0x0000, 0x4020, 0x0000 }, stub.LastHoldingWrite.Values);
        Assert.Equal((ushort)20, stub.LastHoldingWrite.Start);
        Assert.Equal(2, stub.LastHoldingWrite.BlockRegisters);
    }

    [Fact]
    public async Task WriteRegistersAsync_Int16多值按块标记写入()
    {
        await stub.WriteRegistersAsync(1, 30, new short[] { -1, 2 }, RegisterDataType.Int16);

        Assert.Equal(new ushort[] { 0xFFFF, 0x0002 }, stub.LastHoldingWrite.Values);
        Assert.Equal(1, stub.LastHoldingWrite.BlockRegisters);
    }
    [Fact]
    public async Task ReadCoilsAsync_透传原始读取()
    {
        stub.HoldingRegisterResults.Enqueue([]);
        var result = await stub.ReadCoilsAsync(2, 5, 4);

        Assert.Equal(4, result.Length);
    }

    [Fact]
    public async Task ConnectAsync与DisconnectAsync_委托连接管理()
    {
        await stub.ConnectAsync();
        Assert.Equal(1, stub.ConnectCount);
        Assert.True(stub.IsConnected);

        await stub.DisconnectAsync();
        Assert.Equal(1, stub.DisconnectCount);
        Assert.False(stub.IsConnected);
    }

    [Fact]
    public async Task 已取消的令牌_排队前即取消()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => stub.ReadHoldingRegistersAsync(1, 0, 1, cancellationToken: cts.Token));

        Assert.Equal(0, stub.TotalOperations);
    }
}
