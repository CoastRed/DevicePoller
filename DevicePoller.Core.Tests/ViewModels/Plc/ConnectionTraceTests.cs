using System.Net;
using System.Net.Sockets;
using DevicePoller.Core.Logging;
using DevicePoller.Core.Modbus;
using DevicePoller.Core.Tests.TestDoubles;
using DevicePoller.Localization;
using DevicePoller.ViewModels.Plc;
using FluentModbus;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DevicePoller.Core.Tests.ViewModels.Plc;

/// <summary>连接页通讯记录：开关、上限、只看失败、导出与改名</summary>
public sealed class ConnectionTraceTests
{
    private readonly CommunicationTraceHub _hub = new();

    private ConnectionViewModel Create(NullDialogService? dialog = null)
        => new(new StubProtocolClientFactory(), "PLC-A", new ModbusConnectionSettings(), string.Empty)
        {
            TraceHub = _hub,
            DialogService = dialog,
        };

    private static CommunicationRecord Record(int address, string? error = null, string connection = "PLC-A")
        => new(DateTimeOffset.Now, connection, 1, 3, (ushort)address, 1, 5, error, null);

    [Fact]
    public void 开启记录后新记录在前_超过上限丢最旧_关闭后不再接收()
    {
        var connection = Create();
        connection.IsTracing = true;
        for (var i = 0; i < ConnectionViewModel.MaxTraceRows + 10; i++)
        {
            _hub.Publish(Record(i));
        }

        connection.FlushTrace();

        Assert.Equal(ConnectionViewModel.MaxTraceRows, connection.TraceRows.Count);
        Assert.Equal(ConnectionViewModel.MaxTraceRows + 9, connection.TraceRows[0].Address);
        Assert.Equal(10, connection.TraceRows[^1].Address);

        connection.IsTracing = false;
        Assert.False(_hub.IsActive("PLC-A"));
    }

    [Fact]
    public void 仅看失败可切换_清空移除全部()
    {
        var connection = Create();
        connection.IsTracing = true;
        _hub.Publish(Record(0));
        _hub.Publish(Record(1, "超时"));
        connection.FlushTrace();

        connection.TraceFailuresOnly = true;
        var failed = Assert.Single(connection.TraceRows);
        Assert.Equal(("超时", true), (failed.ResultText, failed.IsFailed));

        _hub.Publish(Record(2));
        connection.FlushTrace();
        Assert.Single(connection.TraceRows);

        connection.TraceFailuresOnly = false;
        Assert.Equal(3, connection.TraceRows.Count);

        connection.ClearTraceCommand.Execute(null);
        Assert.Empty(connection.TraceRows);
        connection.TraceFailuresOnly = true;
        Assert.Empty(connection.TraceRows);
    }

    [Fact]
    public async Task 导出按时间先后写出当前显示的记录()
    {
        var path = Path.GetTempFileName();
        try
        {
            var connection = Create(new NullDialogService { SaveFilePath = path });
            connection.IsTracing = true;
            _hub.Publish(Record(100));
            _hub.Publish(Record(200, "超时"));
            connection.FlushTrace();

            await connection.ExportTraceCommand.ExecuteAsync(null);

            var lines = await File.ReadAllLinesAsync(path);
            Assert.Equal(3, lines.Length);
            Assert.Contains("100", lines[1]);
            Assert.Contains(LangStrings.Get("Trace_Ok"), lines[1]);
            Assert.Contains("超时", lines[2]);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task 改名后按新名订阅()
    {
        var connection = Create();
        connection.IsTracing = true;

        await connection.ApplyConnectionSettingsAsync("PLC-B", string.Empty, new ModbusConnectionSettings());

        Assert.False(_hub.IsActive("PLC-A"));
        Assert.True(_hub.IsActive("PLC-B"));
        connection.Dispose();
        Assert.False(_hub.IsActive("PLC-B"));
    }

    [Fact]
    public async Task 从站异常码经完整客户端写入记录()
    {
        using var server = new ModbusTcpServer();
        server.AddUnit(1);
        server.RequestValidator = (_, _, _, _) => ModbusExceptionCode.IllegalDataAddress;
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        server.Start(new IPEndPoint(IPAddress.Loopback, port));
        var connection = new ConnectionViewModel(
            new ModbusProtocolClientFactory(NullLoggerFactory.Instance, traceHub: _hub),
            "PLC-A",
            new ModbusConnectionSettings { Port = port },
            string.Empty)
        {
            TraceHub = _hub,
        };
        await connection.ConnectAsync();
        connection.IsTracing = true;

        await connection.ReadCommand.ExecuteAsync(null);
        connection.FlushTrace();

        var row = Assert.Single(connection.TraceRows);
        Assert.StartsWith(LangStrings.Format("Trace_Exception", 2, string.Empty), row.ResultText);
        await connection.DisconnectAsync();
        server.Stop();
    }
}
