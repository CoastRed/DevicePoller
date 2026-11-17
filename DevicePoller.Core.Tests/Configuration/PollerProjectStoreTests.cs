using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using Xunit;

namespace DevicePoller.Core.Tests.Configuration;

public sealed class PollerProjectStoreTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"DevicePollerStore_{Guid.NewGuid():N}.json");

    public void Dispose()
    {
        if (File.Exists(_path))
        {
            File.Delete(_path);
        }
    }

    [Fact]
    public void Save与Load_往返保留监控分组点位与标签()
    {
        var project = new PollerProject
        {
            Connections =
            [
                new ConnectionConfig
                {
                    Name = "PLC-A",
                    Settings = new ModbusConnectionSettings { Host = "127.0.0.1", Port = 1502 },
                    Polling = new PollingConfig
                    {
                        IntervalMs = 500,
                        Points = [new PollPointConfig { FunctionCode = ModbusFunctionCode.ReadHoldingRegisters, Address = 0, DataType = RegisterDataType.Float32 }],
                    },
                },
            ],
            MonitorGroups =
            [
                new MonitorGroupConfig
                {
                    ConnectionName = "PLC-A",
                    Points =
                    [
                        new MonitorPointConfig
                        {
                            Name = "炉温",
                            SlaveId = 2,
                            FunctionCode = ModbusFunctionCode.ReadCoils,
                            Address = 3,
                            DataType = RegisterDataType.UInt16,
                            Tags = ["温度", "产线A"],
                        },
                        new MonitorPointConfig { FunctionCode = ModbusFunctionCode.ReadInputRegisters, Address = 10, DataType = RegisterDataType.Float64 },
                    ],
                },
            ],
        };

        PollerProjectStore.Save(project, _path);
        var loaded = PollerProjectStore.Load(_path);

        var group = Assert.Single(loaded.MonitorGroups);
        Assert.Equal("PLC-A", group.ConnectionName);
        Assert.Equal(2, group.Points.Count);
        Assert.Equal("炉温", group.Points[0].Name);
        Assert.Equal(ModbusFunctionCode.ReadCoils, group.Points[0].FunctionCode);
        Assert.Equal((byte)2, group.Points[0].SlaveId);
        Assert.Equal((ushort)3, group.Points[0].Address);
        Assert.Equal(["温度", "产线A"], group.Points[0].Tags);
        Assert.Equal(RegisterDataType.Float64, group.Points[1].DataType);
        Assert.Equal((byte)1, group.Points[1].SlaveId);
        Assert.Empty(group.Points[1].Tags);

        // 枚举序列化为字符串，便于手工编辑
        var json = File.ReadAllText(_path);
        Assert.Contains("ReadCoils", json);
    }

    [Fact]
    public void Load_旧格式工程缺监控分组与标签字段时回退为默认值()
    {
        const string legacyJson = """
            {
              "SchemaVersion": 1,
              "Connections": [],
              "MonitorGroups": [
                {
                  "ConnectionName": "PLC-A",
                  "Points": [
                    { "FunctionCode": "ReadCoils", "Address": 1, "DataType": "UInt16" }
                  ]
                }
              ],
              "Log": { "MinimumLevel": "Information", "HexValuesEnabled": false }
            }
            """;
        File.WriteAllText(_path, legacyJson);

        var loaded = PollerProjectStore.Load(_path);

        Assert.Empty(loaded.Connections);
        var group = Assert.Single(loaded.MonitorGroups);
        var point = Assert.Single(group.Points);
        Assert.Equal(ModbusFunctionCode.ReadCoils, point.FunctionCode);
        Assert.Equal((byte)1, point.SlaveId);
        Assert.Equal(string.Empty, point.Name);
        Assert.Empty(point.Tags);
    }
}
