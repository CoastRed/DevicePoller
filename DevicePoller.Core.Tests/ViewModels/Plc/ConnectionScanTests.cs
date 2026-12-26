using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using DevicePoller.Core.Tests.TestDoubles;
using DevicePoller.Localization;
using DevicePoller.ViewModels.Plc;
using Xunit;

namespace DevicePoller.Core.Tests.ViewModels.Plc;

public sealed class ConnectionScanTests
{
    private readonly SingleStubProtocolClientFactory _factory = new();
    private readonly PlcClientViewModel _client;
    private readonly PlcMonitorViewModel _monitor;

    public ConnectionScanTests()
    {
        var dialog = new NullDialogService();
        var project = new PollerProject { Connections = [new ConnectionConfig { Name = "PLC-A" }] };
        _client = new PlcClientViewModel(_factory, dialog, project);
        _monitor = new PlcMonitorViewModel(_factory, _client, project, dialog);
    }

    private ConnectionViewModel Connection => _client.Connections[0];

    [Fact]
    public async Task 从站扫描_未连接也可扫_结果加入轮询与监控点位()
    {
        Connection.ScanLastSlaveId = "3";
        var saves = 0;
        _client.ProjectChanged += (_, _) => saves++;

        await Connection.ScanSlavesCommand.ExecuteAsync(null);

        Assert.Equal([1, 2, 3], Connection.ScanResults.Select(r => (int)r.SlaveId));
        Assert.False(Connection.IsScanning);
        Assert.Equal(1, _factory.Client.DisposeCount);

        Connection.AddScanToPollingCommand.Execute(null);
        Connection.AddScanToPollingCommand.Execute(null);

        Assert.Equal(3, Connection.PollPoints.Count);
        Assert.Equal(LangStrings.Format("Scan_AddedPolling", 0, 3), Connection.ScanStatusText);
        Assert.Equal(1, saves);

        Connection.AddScanToMonitorCommand.Execute(null);

        var group = Assert.Single(_monitor.Groups);
        Assert.Equal("PLC-A", group.ConnectionName);
        Assert.Equal(3, group.Points.Count);
    }

    [Fact]
    public async Task 地址扫描_相邻可读块合并为一个区间()
    {
        Connection.ScanEndAddress = "299";

        await Connection.ScanAddressesCommand.ExecuteAsync(null);

        var row = Assert.Single(Connection.ScanResults);
        Assert.Equal((0, 299, 300), ((int)row.Start!, (int)row.End!, row.Count));
        Assert.Equal(100d, Connection.ScanProgress);
    }

    [Fact]
    public async Task 结果超过上限_不生成点位()
    {
        Connection.ScanEndAddress = "2500";
        await Connection.ScanAddressesCommand.ExecuteAsync(null);

        Connection.AddScanToPollingCommand.Execute(null);

        Assert.Empty(Connection.PollPoints);
        Assert.Equal(LangStrings.Format("Scan_TooManyPoints", 2501, ConnectionViewModel.MaxScanPoints), Connection.ScanStatusText);
    }

    [Fact]
    public async Task 取消扫描_保留已有结果并停止请求()
    {
        _factory.Client.OperationDelayMilliseconds = 20;
        var scanning = Connection.ScanSlavesCommand.ExecuteAsync(null);
        Assert.True(Connection.IsScanning);
        Assert.False(Connection.ScanAddressesCommand.CanExecute(null));

        Connection.CancelScanCommand.Execute(null);
        await scanning;

        Assert.False(Connection.IsScanning);
        Assert.Equal(LangStrings.Get("Scan_Cancelled"), Connection.ScanStatusText);
        Assert.True(_factory.Client.TotalOperations < 247);
    }
}
