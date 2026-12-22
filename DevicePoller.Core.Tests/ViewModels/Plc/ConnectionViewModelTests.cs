using System.Collections.Generic;
using System.Globalization;
using RentADeveloper.ResXLocalization;
using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using DevicePoller.Core.Tests.TestDoubles;
using DevicePoller.Localization;
using DevicePoller.Models;
using DevicePoller.ViewModels.Plc;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace DevicePoller.Core.Tests.ViewModels.Plc;

public sealed class ConnectionViewModelTests
{
    [Fact]
    public void 轮询点位数据类型选项_包含位区类型()
    {
        var connection = CreateConnection();

        Assert.Contains(RegisterDataType.Bool, ConnectionViewModel.PointDataTypeOptions);
        Assert.Contains(RegisterDataType.Bool, connection.NewPointDataTypeOptions);
    }

    [Fact]
    public void 轮询添加点位_位区与寄存器类型不匹配时拒绝()
    {
        var connection = CreateConnection();
        connection.NewPointFunctionCode = ModbusFunctionCode.ReadCoils;
        connection.NewPointDataType = RegisterDataType.Int16;
        connection.NewPointAddress = "0";
        connection.NewPointCount = "1";

        connection.AddPollPointCommand.Execute(null);

        Assert.Empty(connection.PollPoints);
        Assert.Equal(DevicePoller.Localization.LangStrings.Get("Mon_TypeMismatch"), connection.PollStatusText);
    }

    [Fact]
    public void 轮询添加点位_保留功能码与数据类型并按寄存器数步进()
    {
        var connection = CreateConnection();
        connection.NewPointFunctionCode = ModbusFunctionCode.ReadInputRegisters;
        connection.NewPointDataType = RegisterDataType.Int32;
        connection.NewPointSlaveId = "3";
        connection.NewPointAddress = "10";
        connection.NewPointCount = "2";

        connection.AddPollPointCommand.Execute(null);

        Assert.Equal(2, connection.PollPoints.Count);
        Assert.All(connection.PollPoints, point =>
        {
            Assert.Equal(ModbusFunctionCode.ReadInputRegisters, point.FunctionCode);
            Assert.Equal(RegisterDataType.Int32, point.DataType);
        });
        Assert.Equal((ushort)10, connection.PollPoints[0].Address);
        Assert.Equal((ushort)12, connection.PollPoints[1].Address);
    }

    [Fact]
    public void 轮询点位构造_独立保留站号并自动规范数据类型组合()
    {
        var coil = new PollPointRow(3, ModbusFunctionCode.ReadCoils, 0, RegisterDataType.Int32);
        var holding = new PollPointRow(4, ModbusFunctionCode.ReadHoldingRegisters, 0, RegisterDataType.Bool);

        Assert.Equal((byte)3, coil.SlaveId);
        Assert.Equal((byte)4, holding.SlaveId);
        Assert.Equal(RegisterDataType.Bool, coil.DataType);
        Assert.Equal(RegisterDataType.Int16, holding.DataType);
    }

    [Fact]
    public void 轮询配置导出_保留独立站号与功能码数据类型()
    {
        var connection = CreateConnection();
        connection.NewPointSlaveId = "5";
        connection.NewPointFunctionCode = ModbusFunctionCode.ReadInputRegisters;
        connection.NewPointDataType = RegisterDataType.Float32;
        connection.NewPointAddress = "8";
        connection.NewPointCount = "1";
        connection.AddPollPointCommand.Execute(null);

        var config = connection.ExportPollingConfig();
        var point = Assert.Single(config!.Points);
        Assert.Equal((byte)5, point.SlaveId);
        Assert.Equal(ModbusFunctionCode.ReadInputRegisters, point.FunctionCode);
        Assert.Equal(RegisterDataType.Float32, point.DataType);
        Assert.Equal((ushort)8, point.Address);
    }

    [Fact]
    public async Task 轮询启动_不再依赖读取面板从站号()
    {
        var connection = CreateConnection();
        connection.ReadSlaveId = "abc";
        connection.NewPointSlaveId = "2";
        connection.NewPointFunctionCode = ModbusFunctionCode.ReadHoldingRegisters;
        connection.NewPointDataType = RegisterDataType.Int16;
        connection.NewPointAddress = "0";
        connection.NewPointCount = "1";
        connection.AddPollPointCommand.Execute(null);
        await connection.ConnectCommand.ExecuteAsync(null);

        try
        {
            connection.StartPollingCommand.Execute(null);
            Assert.True(connection.IsPolling);
        }
        finally
        {
            connection.StopPollingCommand.Execute(null);
        }
    }

    [Fact]
    public void 轮询添加点位_站号无效时拒绝()
    {
        var connection = CreateConnection();
        connection.NewPointSlaveId = "256";
        connection.NewPointAddress = "0";
        connection.NewPointCount = "1";

        connection.AddPollPointCommand.Execute(null);

        Assert.Empty(connection.PollPoints);
        Assert.Equal(DevicePoller.Localization.LangStrings.Get("Status_ParseInvalid"), connection.PollStatusText);
    }

    [Fact]
    public void 轮询添加点位_不同站号相同点位允许并存()
    {
        var connection = CreateConnection();
        connection.NewPointFunctionCode = ModbusFunctionCode.ReadHoldingRegisters;
        connection.NewPointDataType = RegisterDataType.Int16;
        connection.NewPointAddress = "0";
        connection.NewPointCount = "1";

        connection.NewPointSlaveId = "1";
        connection.AddPollPointCommand.Execute(null);
        connection.NewPointSlaveId = "2";
        connection.AddPollPointCommand.Execute(null);
        connection.AddPollPointCommand.Execute(null);

        Assert.Equal(2, connection.PollPoints.Count);
        Assert.Equal(DevicePoller.Localization.LangStrings.Format("Poll_PointsAdded", 0, 1), connection.PollStatusText);
    }

    [Fact]
    public void 轮询配置加载_保留独立站号()
    {
        var connection = CreateConnection();
        connection.ApplyPollingConfig(new PollingConfig
        {
            IntervalMs = 100,
            Points =
            [
                new PollPointConfig { SlaveId = 7, FunctionCode = ModbusFunctionCode.ReadHoldingRegisters, Address = 9, DataType = RegisterDataType.Int16 },
            ],
        });

        var row = Assert.Single(connection.PollPoints);
        Assert.Equal((byte)7, row.SlaveId);
    }

    [Fact]
    public void 轮询点位初始值保持空显示()
    {
        var row = new PollPointRow(1, ModbusFunctionCode.ReadHoldingRegisters, 0, RegisterDataType.Int16);

        Assert.Equal(string.Empty, row.Value);
        Assert.False(row.IsValueFailed);
    }

    [Fact]
    public void 轮询读取成功后清除失败状态()
    {
        var row = new PollPointRow(1, ModbusFunctionCode.ReadHoldingRegisters, 0, RegisterDataType.Int16);
        row.MarkError("连接超时");

        row.Update(new RegisterRow(0, "123", string.Empty), "12:00:00.000");

        Assert.Equal("123", row.Value);
        Assert.False(row.IsValueFailed);
        Assert.Null(row.Error);
        Assert.Equal("12:00:00.000", row.LastUpdate);
    }

    [Fact]
    public void 轮询读取失败后显示红色失败文本并保留原因()
    {
        var row = new PollPointRow(1, ModbusFunctionCode.ReadHoldingRegisters, 0, RegisterDataType.Int16);
        row.Update(new RegisterRow(0, "123", string.Empty), "12:00:00.000");

        row.MarkError("连接超时");

        Assert.Equal(DevicePoller.Localization.LangStrings.Get("Mon_ReadFailed"), row.Value);
        Assert.True(row.IsValueFailed);
        Assert.Equal("连接超时", row.Error);
    }

    [Fact]
    public void 读取面板_切换位区功能码时自动切换Bool数据类型()
    {
        var connection = CreateConnection();
        connection.ReadDataType = RegisterDataType.Int16;

        connection.ReadFunctionCode = ModbusFunctionCode.ReadCoils;
        Assert.Equal(RegisterDataType.Bool, connection.ReadDataType);

        connection.ReadFunctionCode = ModbusFunctionCode.ReadHoldingRegisters;
        Assert.Equal(RegisterDataType.Int16, connection.ReadDataType);
    }

    [Fact]
    public async Task 读取面板_位区数据类型不匹配时拒绝执行()
    {
        var connection = CreateConnection();
        connection.ReadFunctionCode = ModbusFunctionCode.ReadCoils;
        connection.ReadDataType = RegisterDataType.Int16;
        connection.ReadCount = "1";

        await connection.ReadCommand.ExecuteAsync(null);

        Assert.Equal(DevicePoller.Localization.LangStrings.Get("Mon_TypeMismatch"), connection.ReadStatusText);
    }

    [Fact]
    public async Task 读取面板_数量为0时拒绝执行()
    {
        var connection = CreateConnection();
        connection.ReadFunctionCode = ModbusFunctionCode.ReadHoldingRegisters;
        connection.ReadDataType = RegisterDataType.Int16;
        connection.ReadCount = "0";

        await connection.ReadCommand.ExecuteAsync(null);

        Assert.Equal(DevicePoller.Localization.LangStrings.Get("Status_ParseInvalid"), connection.ReadStatusText);
    }

    [Fact]
    public void 写入面板_切换功能码时自动切换数据类型并通知下拉框()
    {
        var connection = CreateConnection();
        connection.WriteDataType = RegisterDataType.Int16;
        var changed = new List<string>();
        connection.PropertyChanged += (_, e) => changed.Add(e.PropertyName ?? string.Empty);

        connection.WriteFunctionCode = ModbusFunctionCode.WriteCoils;
        Assert.Equal(RegisterDataType.Bool, connection.WriteDataType);
        Assert.Contains(nameof(ConnectionViewModel.WriteDataType), changed);

        connection.WriteFunctionCode = ModbusFunctionCode.WriteHoldingRegisters;
        Assert.Equal(RegisterDataType.Int16, connection.WriteDataType);
    }

    [Fact]
    public void 写入面板_数据类型选项与读取面板保持一致()
    {
        Assert.Equal(ConnectionViewModel.ReadDataTypeOptions, ConnectionViewModel.WriteDataTypeOptions);
        Assert.Contains(RegisterDataType.Bool, ConnectionViewModel.WriteDataTypeOptions);
        Assert.Contains(RegisterDataType.Int16, ConnectionViewModel.WriteDataTypeOptions);
    }

    [Fact]
    public async Task 写入面板_线圈数据类型不匹配时拒绝执行()
    {
        var factory = new SingleStubProtocolClientFactory();
        var connection = new ConnectionViewModel(factory, "PLC-A", new ModbusConnectionSettings(), string.Empty);
        connection.WriteFunctionCode = ModbusFunctionCode.WriteCoils;
        connection.WriteDataType = RegisterDataType.Int16;
        connection.WriteValues = "1";
        await connection.ConnectCommand.ExecuteAsync(null);

        await connection.WriteCommand.ExecuteAsync(null);

        Assert.Equal(DevicePoller.Localization.LangStrings.Get("Mon_TypeMismatch"), connection.WriteStatusText);
        Assert.Equal(0, factory.Client.TotalOperations);
    }

    [Fact]
    public async Task 写入面板_线圈值只允许0和1并按位写入()
    {
        var factory = new SingleStubProtocolClientFactory();
        var connection = new ConnectionViewModel(factory, "PLC-A", new ModbusConnectionSettings(), string.Empty);
        connection.WriteFunctionCode = ModbusFunctionCode.WriteCoils;
        connection.WriteDataType = RegisterDataType.Bool;
        connection.WriteStartAddress = "7";
        connection.WriteValues = "1,0,1";
        await connection.ConnectCommand.ExecuteAsync(null);

        await connection.WriteCommand.ExecuteAsync(null);

        Assert.Equal((ushort)7, factory.Client.LastMultipleCoilWrite.Start);
        Assert.Equal([true, false, true], factory.Client.LastMultipleCoilWrite.Values);
        Assert.Equal("8", connection.WriteTargetAddress);
    }

    [Fact]
    public async Task 写入面板_线圈值包含非01时拒绝执行()
    {
        var factory = new SingleStubProtocolClientFactory();
        var connection = new ConnectionViewModel(factory, "PLC-A", new ModbusConnectionSettings(), string.Empty);
        connection.WriteFunctionCode = ModbusFunctionCode.WriteCoils;
        connection.WriteDataType = RegisterDataType.Bool;
        connection.WriteValues = "1,2";
        await connection.ConnectCommand.ExecuteAsync(null);

        await connection.WriteCommand.ExecuteAsync(null);

        Assert.Equal(DevicePoller.Localization.LangStrings.Get("Status_WriteCoilValuesInvalid"), connection.WriteStatusText);
        Assert.Equal(0, factory.Client.TotalOperations);
    }

    [Fact]
    public void 写入面板_保持寄存器目标地址使用4xxxx约定()
    {
        var connection = CreateConnection();
        connection.WriteFunctionCode = ModbusFunctionCode.WriteHoldingRegisters;
        connection.WriteStartAddress = "1";

        Assert.Equal("40002", connection.WriteTargetAddress);
    }

    [Fact]
    public async Task 写入面板_保持寄存器数据类型不匹配时拒绝执行()
    {
        var factory = new SingleStubProtocolClientFactory();
        var connection = new ConnectionViewModel(factory, "PLC-A", new ModbusConnectionSettings(), string.Empty);
        connection.WriteDataType = RegisterDataType.Bool;
        connection.WriteValues = "1";
        await connection.ConnectCommand.ExecuteAsync(null);

        await connection.WriteCommand.ExecuteAsync(null);

        Assert.Equal(DevicePoller.Localization.LangStrings.Get("Mon_TypeMismatch"), connection.WriteStatusText);
        Assert.Equal(0, factory.Client.TotalOperations);
    }

    [Fact]
    public async Task 写入面板_从站号或地址无效时拒绝执行()
    {
        var factory = new SingleStubProtocolClientFactory();
        var connection = new ConnectionViewModel(factory, "PLC-A", new ModbusConnectionSettings(), string.Empty);
        await connection.ConnectCommand.ExecuteAsync(null);

        connection.WriteSlaveId = "abc";
        connection.WriteValues = "1";
        await connection.WriteCommand.ExecuteAsync(null);
        Assert.Equal(DevicePoller.Localization.LangStrings.Get("Status_ParseInvalid"), connection.WriteStatusText);

        connection.WriteSlaveId = "1";
        connection.WriteStartAddress = "65536";
        await connection.WriteCommand.ExecuteAsync(null);
        Assert.Equal(DevicePoller.Localization.LangStrings.Get("Status_ParseInvalid"), connection.WriteStatusText);
        Assert.Equal(0, factory.Client.TotalOperations);
    }

    [Theory]
    [InlineData("   ")]
    [InlineData("1,a")]
    public async Task 写入面板_线圈空值或无效值时拒绝执行(string values)
    {
        var factory = new SingleStubProtocolClientFactory();
        var connection = new ConnectionViewModel(factory, "PLC-A", new ModbusConnectionSettings(), string.Empty);
        connection.WriteFunctionCode = ModbusFunctionCode.WriteCoils;
        connection.WriteValues = values;
        await connection.ConnectCommand.ExecuteAsync(null);

        await connection.WriteCommand.ExecuteAsync(null);

        Assert.Equal(DevicePoller.Localization.LangStrings.Get("Status_WriteCoilValuesInvalid"), connection.WriteStatusText);
        Assert.Equal(0, factory.Client.TotalOperations);
    }

    [Fact]
    public async Task 写入面板_保持寄存器空值时拒绝执行()
    {
        var factory = new SingleStubProtocolClientFactory();
        var connection = new ConnectionViewModel(factory, "PLC-A", new ModbusConnectionSettings(), string.Empty);
        connection.WriteFunctionCode = ModbusFunctionCode.WriteHoldingRegisters;
        connection.WriteDataType = RegisterDataType.Int16;
        connection.WriteValues = "   ";
        await connection.ConnectCommand.ExecuteAsync(null);

        await connection.WriteCommand.ExecuteAsync(null);

        Assert.Equal(DevicePoller.Localization.LangStrings.Get("Status_WriteValuesInvalid"), connection.WriteStatusText);
        Assert.Equal(0, factory.Client.TotalOperations);
    }

    [Fact]
    public async Task 写入面板_寄存器值超出类型范围时拒绝执行()
    {
        var factory = new SingleStubProtocolClientFactory();
        var connection = new ConnectionViewModel(factory, "PLC-A", new ModbusConnectionSettings(), string.Empty);
        connection.WriteFunctionCode = ModbusFunctionCode.WriteHoldingRegisters;
        connection.WriteDataType = RegisterDataType.Int16;
        connection.WriteValues = "32768";
        await connection.ConnectCommand.ExecuteAsync(null);

        await connection.WriteCommand.ExecuteAsync(null);

        Assert.Equal(DevicePoller.Localization.LangStrings.Get("Status_WriteValuesInvalid"), connection.WriteStatusText);
        Assert.Equal(0, factory.Client.TotalOperations);
    }

    [Fact]
    public async Task 写入面板_参数无效时未连接也先校验()
    {
        var factory = new SingleStubProtocolClientFactory();
        var connection = new ConnectionViewModel(factory, "PLC-A", new ModbusConnectionSettings(), string.Empty);
        connection.WriteFunctionCode = ModbusFunctionCode.WriteCoils;
        connection.WriteDataType = RegisterDataType.Bool;
        connection.WriteValues = "2";

        await connection.WriteCommand.ExecuteAsync(null);

        Assert.Equal(DevicePoller.Localization.LangStrings.Get("Status_WriteCoilValuesInvalid"), connection.WriteStatusText);
        Assert.Equal(0, factory.Client.ConnectCount);
    }

    [Fact]
    public async Task 写入面板_线圈数量超出上限时拒绝执行()
    {
        var factory = new SingleStubProtocolClientFactory();
        var connection = new ConnectionViewModel(factory, "PLC-A", new ModbusConnectionSettings(), string.Empty);
        connection.WriteFunctionCode = ModbusFunctionCode.WriteCoils;
        connection.WriteDataType = RegisterDataType.Bool;
        connection.WriteValues = string.Join(",", Enumerable.Repeat("1", 1969));
        await connection.ConnectCommand.ExecuteAsync(null);

        await connection.WriteCommand.ExecuteAsync(null);

        Assert.Equal(DevicePoller.Localization.LangStrings.Get("Status_WriteCountInvalid"), connection.WriteStatusText);
        Assert.Equal(0, factory.Client.TotalOperations);
    }

    [Fact]
    public async Task 写入面板_保持寄存器数量超出上限时拒绝执行()
    {
        var factory = new SingleStubProtocolClientFactory();
        var connection = new ConnectionViewModel(factory, "PLC-A", new ModbusConnectionSettings(), string.Empty);
        connection.WriteFunctionCode = ModbusFunctionCode.WriteHoldingRegisters;
        connection.WriteDataType = RegisterDataType.UInt16;
        connection.WriteValues = string.Join(",", Enumerable.Repeat("1", 124));
        await connection.ConnectCommand.ExecuteAsync(null);

        await connection.WriteCommand.ExecuteAsync(null);

        Assert.Equal(DevicePoller.Localization.LangStrings.Get("Status_WriteCountInvalid"), connection.WriteStatusText);
        Assert.Equal(0, factory.Client.TotalOperations);
    }

    [Fact]
    public async Task 写入面板_多寄存器地址范围越界时拒绝执行()
    {
        var factory = new SingleStubProtocolClientFactory();
        var connection = new ConnectionViewModel(factory, "PLC-A", new ModbusConnectionSettings(), string.Empty);
        connection.WriteFunctionCode = ModbusFunctionCode.WriteHoldingRegisters;
        connection.WriteDataType = RegisterDataType.Float32;
        connection.WriteStartAddress = "65535";
        connection.WriteValues = "1";
        await connection.ConnectCommand.ExecuteAsync(null);

        await connection.WriteCommand.ExecuteAsync(null);

        Assert.Equal(DevicePoller.Localization.LangStrings.Get("Status_WriteAddressOutOfRange"), connection.WriteStatusText);
        Assert.Equal(0, factory.Client.TotalOperations);
    }

    [Fact]
    public async Task 写入面板_线圈地址范围越界时拒绝执行()
    {
        var factory = new SingleStubProtocolClientFactory();
        var connection = new ConnectionViewModel(factory, "PLC-A", new ModbusConnectionSettings(), string.Empty);
        connection.WriteFunctionCode = ModbusFunctionCode.WriteCoils;
        connection.WriteDataType = RegisterDataType.Bool;
        connection.WriteStartAddress = "65535";
        connection.WriteValues = "1,0";
        await connection.ConnectCommand.ExecuteAsync(null);

        await connection.WriteCommand.ExecuteAsync(null);

        Assert.Equal(DevicePoller.Localization.LangStrings.Get("Status_WriteAddressOutOfRange"), connection.WriteStatusText);
        Assert.Equal(0, factory.Client.TotalOperations);
    }

    [Fact]
    public void 语言热切换_刷新分组与轮询行持久展示()
    {
        var connection = CreateConnection();
        connection.NewPointFunctionCode = ModbusFunctionCode.ReadHoldingRegisters;
        connection.NewPointDataType = RegisterDataType.Int16;
        connection.NewPointSlaveId = "1";
        connection.NewPointAddress = "0";
        connection.NewPointCount = "1";
        connection.AddPollPointCommand.Execute(null);
        var row = Assert.Single(connection.PollPoints);
        var originalCulture = Localizer.Current.CurrentCulture;
        var changedProperties = new List<string>();
        connection.PropertyChanged += (_, e) => changedProperties.Add(e.PropertyName ?? string.Empty);

        try
        {
            Localizer.Current.CurrentCulture = CultureInfo.InvariantCulture;
            var chineseGroup = connection.GroupDisplay;
            var chineseArea = row.AreaDisplay;

            Localizer.Current.CurrentCulture = CultureInfo.GetCultureInfo("en");

            Assert.Contains(nameof(ConnectionViewModel.GroupDisplay), changedProperties);
            Assert.Contains(nameof(ConnectionViewModel.WriteCountText), changedProperties);
            Assert.NotEqual(chineseGroup, connection.GroupDisplay);
            Assert.Equal(Localizer.Current.Get(StringsKeys.Group_Ungrouped), connection.GroupDisplay);
            Assert.NotEqual(chineseArea, row.AreaDisplay);
            Assert.Equal(Localizer.Current.Get(StringsKeys.Poll_TabHolding), row.AreaDisplay);
        }
        finally
        {
            Localizer.Current.CurrentCulture = originalCulture;
        }
    }
    [Fact]
    public async Task 切换语言后_连接与读写轮询状态文案按新文化重算()
    {
        var connection = CreateConnection();
        var originalCulture = Localizer.Current.CurrentCulture;
        try
        {
            Localizer.Current.CurrentCulture = CultureInfo.InvariantCulture;
            Assert.Equal("未连接", connection.StatusText);
            Assert.Equal("就绪", connection.ReadStatusText);

            // 连接成功文案带参数（传输类型）：切换语言后模板换语言、参数保留；读取参数无效为无参数模板
            await connection.ConnectCommand.ExecuteAsync(null);
            Assert.Equal(LangStrings.Format("Status_Connected", ModbusTransport.Tcp), connection.StatusText);
            connection.ReadSlaveId = "x";
            await connection.ReadCommand.ExecuteAsync(null);
            Assert.Equal(LangStrings.Get("Status_ParseInvalid"), connection.ReadStatusText);

            Localizer.Current.CurrentCulture = CultureInfo.GetCultureInfo("en");

            Assert.Equal(LangStrings.Format("Status_Connected", ModbusTransport.Tcp), connection.StatusText);
            Assert.Equal(LangStrings.Get("Status_ParseInvalid"), connection.ReadStatusText);
            Assert.Equal(LangStrings.Get("Status_Ready"), connection.WriteStatusText);
            Assert.Equal(LangStrings.Get("Poll_NotStarted"), connection.PollStatusText);
        }
        finally
        {
            Localizer.Current.CurrentCulture = originalCulture;
        }
    }

    private static ConnectionViewModel CreateConnection()
        => new(new SingleStubProtocolClientFactory(), "PLC-A", new ModbusConnectionSettings(), string.Empty);
}
