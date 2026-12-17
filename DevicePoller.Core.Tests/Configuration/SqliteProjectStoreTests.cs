using System.IO.Ports;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Messaging;
using DevicePoller.Core.Modbus;
using DevicePoller.Core.Serial;
using DevicePoller.Core.Socket;
using Microsoft.Data.Sqlite;
using Xunit;

namespace DevicePoller.Core.Tests.Configuration;

public sealed class SqliteProjectStoreTests : IDisposable
{
    #region 字段与生命周期

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "DevicePollerStoreTests", Guid.NewGuid().ToString("N"));

    public SqliteProjectStoreTests()
    {
        Directory.CreateDirectory(_directory);
    }

    private string DatabasePath => Path.Combine(_directory, AppPaths.DatabaseFileName);

    private string LegacyProjectPath => Path.Combine(_directory, AppPaths.ProjectFileName);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    #endregion

    [Fact]
    public void Load_数据库不存在时创建文件并返回默认工程()
    {
        using (var store = new SqliteProjectStore(DatabasePath))
        {
            var project = store.Load();

            Assert.True(File.Exists(DatabasePath));
            Assert.Equal(new PollerProject().SchemaVersion, project.SchemaVersion);
            Assert.Empty(project.Connections);
            Assert.Empty(project.Simulator.Servers);
            Assert.NotNull(project.Update);
        }
    }

    [Fact]
    public void Save与Load_全部区段完整往返()
    {
        var project = CreateFullProject();
        using var store = new SqliteProjectStore(DatabasePath);

        store.Save(project);
        var loaded = store.Load();

        Assert.Equal("en", loaded.Language);
        Assert.Equal("Debug", loaded.Log.MinimumLevel);
        Assert.True(loaded.Log.HexValuesEnabled);
        Assert.Equal("Dark", loaded.Theme.Name);
        Assert.False(loaded.Update.AutoCheckEnabled);

        var connection = Assert.Single(loaded.Connections);
        Assert.Equal("PLC-A", connection.Name);
        Assert.Equal("产线A", connection.Group);
        Assert.Equal("127.0.0.1", connection.Settings.Host);
        Assert.Equal(1502, connection.Settings.Port);
        Assert.Equal(500, connection.Polling?.IntervalMs);
        var pollPoint = Assert.Single(connection.Polling!.Points);
        Assert.Equal(ModbusFunctionCode.ReadHoldingRegisters, pollPoint.FunctionCode);
        Assert.Equal(RegisterDataType.Float32, pollPoint.DataType);

        var group = Assert.Single(loaded.MonitorGroups);
        Assert.Equal("PLC-A", group.ConnectionName);
        Assert.Equal(["温度", "产线A"], Assert.Single(group.Points).Tags);

        var script = Assert.Single(loaded.MonitorWriteScripts);
        Assert.Equal("联锁写入", script.Name);
        var step = Assert.Single(script.Steps);
        Assert.Equal("12.5", step.ValueText);

        var server = Assert.Single(loaded.Simulator.Servers);
        Assert.Equal("PLC-P", server.Name);
        Assert.Equal(RegisterWordOrder.BADC, server.WordOrder);
        var point = Assert.Single(server.Points);
        Assert.Equal(2, point.UnitId);
        Assert.Equal(SimulatorRandomChangeMode.Values, point.Script?.RandomChange?.Mode);
        var triggerScript = Assert.Single(point.Script!.TriggerScripts);
        Assert.Equal("启动流程", triggerScript.Name);
        Assert.Equal(SimulatorPointStepType.Delay, triggerScript.Steps[0].StepType);
        Assert.Equal("{value} * 2", triggerScript.Steps[1].ValueExpression);
        var slave = Assert.Single(server.Slaves);
        Assert.Equal(42, slave.HoldingRegisterValues[3]);

        var writeScript = Assert.Single(loaded.Simulator.WriteScripts);
        Assert.Equal("一键复位", writeScript.Name);
        Assert.Equal(8, Assert.Single(writeScript.Steps).Address);

        var socket = Assert.Single(loaded.SocketSessions);
        Assert.Equal("设备A", socket.Name);
        Assert.Equal("测试组", socket.Group);
        Assert.Equal(SocketSessionKind.TcpServer, socket.Settings.Kind);
        Assert.Equal(SendChecksumMode.Crc16Modbus, socket.Settings.ChecksumMode);
        var preset = Assert.Single(socket.PresetMessages);
        Assert.Equal(DebugScriptType.AutoReply, preset.ScriptType);
        Assert.Equal(DebugMatchType.Prefix, preset.MatchType);
        Assert.Equal("1=01, 3=03", preset.GroupMatchRules);

        var serial = Assert.Single(loaded.SerialSessions);
        Assert.Equal("温控表485", serial.Name);
        Assert.Equal(SerialPortParity.Even, serial.Settings.Parity);
        Assert.Equal(TextEncodingKind.Gbk, serial.Settings.TextEncoding);
        Assert.Equal(50, Assert.Single(serial.PresetMessages).ReplyDelayMilliseconds);
    }

    [Fact]
    public void Save_重复保存按最新内容覆盖且保持列表顺序()
    {
        using var store = new SqliteProjectStore(DatabasePath);
        store.Save(new PollerProject
        {
            Connections = [new ConnectionConfig { Name = "B" }, new ConnectionConfig { Name = "A" }, new ConnectionConfig { Name = "C" }],
            SocketSessions = [new SocketSessionConfig { Name = "S1" }],
        });

        store.Save(new PollerProject
        {
            Connections = [new ConnectionConfig { Name = "C" }, new ConnectionConfig { Name = "B" }],
        });

        var loaded = store.Load();
        Assert.Equal(["C", "B"], loaded.Connections.Select(static item => item.Name));
        Assert.Empty(loaded.SocketSessions);
    }

    [Fact]
    public void Load_数据库为空且存在旧版JSON时自动导入并保留原文件()
    {
        File.WriteAllText(LegacyProjectPath, """
            {
              "SchemaVersion": 2,
              "Connections": [],
              "MonitorGroups": [
                { "ConnectionName": "PLC-OLD", "Points": [ { "FunctionCode": "ReadCoils", "Address": 1, "DataType": "UInt16" } ] }
              ],
              "Log": { "MinimumLevel": "Warning", "HexValuesEnabled": true }
            }
            """);

        using (var store = new SqliteProjectStore(DatabasePath))
        {
            var imported = store.Load();

            Assert.Equal(5, imported.SchemaVersion);
            Assert.Equal("PLC-OLD", Assert.Single(imported.MonitorGroups).ConnectionName);
            Assert.Equal("Warning", imported.Log.MinimumLevel);
            Assert.True(imported.Log.HexValuesEnabled);
        }

        // 原文件保留作备份；删除后再加载仍从数据库读取
        Assert.True(File.Exists(LegacyProjectPath));
        File.Delete(LegacyProjectPath);
        using var reopened = new SqliteProjectStore(DatabasePath);
        Assert.Equal("PLC-OLD", Assert.Single(reopened.Load().MonitorGroups).ConnectionName);
    }

    [Fact]
    public void Load_数据库已有数据时忽略旧版JSON()
    {
        using (var store = new SqliteProjectStore(DatabasePath))
        {
            store.Save(new PollerProject { Language = "en", Connections = [new ConnectionConfig { Name = "NEW" }] });
        }

        File.WriteAllText(LegacyProjectPath, """{ "SchemaVersion": 5, "Connections": [ { "Name": "OLD" } ] }""");

        using var reopened = new SqliteProjectStore(DatabasePath);
        var loaded = reopened.Load();
        Assert.Equal("en", loaded.Language);
        Assert.Equal("NEW", Assert.Single(loaded.Connections).Name);
    }

    [Fact]
    public void Save_顶层实体按行写入且名称与分组为独立列()
    {
        using var store = new SqliteProjectStore(DatabasePath);
        store.Save(CreateFullProject());
        store.Dispose();

        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = DatabasePath, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT sort_order, name, group_name, payload FROM socket_sessions";
        using (var reader = command.ExecuteReader())
        {
            Assert.True(reader.Read());
            Assert.Equal(0, reader.GetInt32(0));
            Assert.Equal("设备A", reader.GetString(1));
            Assert.Equal("测试组", reader.GetString(2));
            Assert.Contains("\"Kind\": \"TcpServer\"", reader.GetString(3));
            Assert.False(reader.Read());
        }

        command.CommandText = "PRAGMA user_version";
        Assert.Equal(1L, (long)command.ExecuteScalar()!);
    }

    private static PollerProject CreateFullProject() => new()
    {
        Language = "en",
        Log = new LogSettings { MinimumLevel = "Debug", HexValuesEnabled = true },
        Theme = new ThemeSettings { Name = "Dark" },
        Update = new UpdateSettings { AutoCheckEnabled = false },
        Connections =
        [
            new ConnectionConfig
            {
                Name = "PLC-A",
                Group = "产线A",
                Settings = new ModbusConnectionSettings { Host = "127.0.0.1", Port = 1502 },
                Polling = new PollingConfig
                {
                    IntervalMs = 500,
                    Points = [new PollPointConfig { Address = 0, DataType = RegisterDataType.Float32 }],
                },
            },
        ],
        MonitorGroups =
        [
            new MonitorGroupConfig
            {
                ConnectionName = "PLC-A",
                Points = [new MonitorPointConfig { Name = "炉温", Tags = ["温度", "产线A"] }],
            },
        ],
        MonitorWriteScripts =
        [
            new MonitorWriteScriptConfig
            {
                Name = "联锁写入",
                Steps = [new MonitorWriteStepConfig { ConnectionName = "PLC-A", Address = 4, ValueText = "12.5" }],
            },
        ],
        Simulator = new SimulatorConfig
        {
            Servers =
            [
                new SimulatedServerConfig
                {
                    Name = "PLC-P",
                    WordOrder = RegisterWordOrder.BADC,
                    Points =
                    [
                        new SimulatedPointConfig
                        {
                            UnitId = 2,
                            Script = new SimulatedPointScriptConfig
                            {
                                RandomChange = new SimulatorRandomChangeConfig { Enabled = true, Mode = SimulatorRandomChangeMode.Values },
                                TriggerScripts =
                                [
                                    new SimulatedPointTriggerScriptConfig
                                    {
                                        Name = "启动流程",
                                        Steps =
                                        [
                                            new SimulatedPointStepConfig { StepType = SimulatorPointStepType.Delay, DelayMilliseconds = 100 },
                                            new SimulatedPointStepConfig { StepType = SimulatorPointStepType.Write, TargetAddress = 12, ValueExpression = "{value} * 2" },
                                        ],
                                    },
                                ],
                            },
                        },
                    ],
                    Slaves = [new SimulatedSlaveStorageConfig { UnitId = 1, HoldingRegisterValues = new Dictionary<ushort, ushort> { [3] = 42 } }],
                },
            ],
            WriteScripts =
            [
                new SimulatorWriteScriptConfig
                {
                    Name = "一键复位",
                    Steps = [new SimulatorWriteStepConfig { ServerName = "PLC-P", Address = 8, ValueText = "0" }],
                },
            ],
        },
        SocketSessions =
        [
            new SocketSessionConfig
            {
                Name = "设备A",
                Group = "测试组",
                Settings = new SocketSessionSettings { Kind = SocketSessionKind.TcpServer, Port = 9000, ChecksumMode = SendChecksumMode.Crc16Modbus },
                PresetMessages =
                [
                    new SocketPresetMessageConfig
                    {
                        Name = "应答",
                        Content = "01 03",
                        UseHex = true,
                        ScriptType = DebugScriptType.AutoReply,
                        Enabled = true,
                        MatchType = DebugMatchType.Prefix,
                        MatchPattern = "01",
                        GroupMatchRules = "1=01, 3=03",
                    },
                ],
            },
        ],
        SerialSessions =
        [
            new SerialSessionConfig
            {
                Name = "温控表485",
                Settings = new SerialSessionSettings { PortName = "COM3", Parity = SerialPortParity.Even, TextEncoding = TextEncodingKind.Gbk },
                PresetMessages = [new SocketPresetMessageConfig { Name = "应答温度", Content = "01 03 02 00 FA", UseHex = true, ReplyDelayMilliseconds = 50 }],
            },
        ],
    };
}