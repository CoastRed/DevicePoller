using DevicePoller.Core.Serial;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using DevicePoller.Core.Messaging;
using DevicePoller.Core.Socket;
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
    public void Save与Load_往返保留界面语言设置()
    {
        var project = new PollerProject { Language = "en" };

        PollerProjectStore.Save(project, _path);
        var loaded = PollerProjectStore.Load(_path);

        Assert.Equal("en", loaded.Language);
    }

    [Fact]
    public void Save与Load_往返保留监控页一键写入脚本()
    {
        var project = new PollerProject
        {
            MonitorWriteScripts =
            [
                new MonitorWriteScriptConfig
                {
                    Name = "联锁写入",
                    Steps =
                    [
                        new MonitorWriteStepConfig
                        {
                            ConnectionName = "PLC-A",
                            SlaveId = 2,
                            FunctionCode = ModbusFunctionCode.ReadHoldingRegisters,
                            DataType = RegisterDataType.Float32,
                            Address = 4,
                            ValueText = "12.5",
                        },
                    ],
                },
            ],
        };

        PollerProjectStore.Save(project, _path);
        var loaded = PollerProjectStore.Load(_path);

        var script = Assert.Single(loaded.MonitorWriteScripts);
        Assert.Equal("联锁写入", script.Name);
        var step = Assert.Single(script.Steps);
        Assert.Equal("PLC-A", step.ConnectionName);
        Assert.Equal((byte)2, step.SlaveId);
        Assert.Equal(ModbusFunctionCode.ReadHoldingRegisters, step.FunctionCode);
        Assert.Equal(RegisterDataType.Float32, step.DataType);
        Assert.Equal((ushort)4, step.Address);
        Assert.Equal("12.5", step.ValueText);
    }
    [Fact]
    public void Load_旧格式工程缺监控分组与标签字段时回退为默认值()
    {
        const string legacyJson = """
            {
              "SchemaVersion": 2,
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
    [Fact]
    public void Save与Load_往返保留模拟器虚拟PLC点位与原始值()
    {
        var project = new PollerProject
        {
            Simulator = new SimulatorConfig
            {
                Servers =
                [
                    new SimulatedServerConfig
                    {
                        Name = "PLC-A",
                        Tags = ["产线A", "台架"],
                        Protocol = ModbusTransport.Tcp,
                        Host = "127.0.0.1",
                        Port = 502,
                        WordOrder = RegisterWordOrder.BADC,
                        Points =
                        [
                            new SimulatedPointConfig
                            {
                                UnitId = 1,
                                Name = "温度",
                                FunctionCode = ModbusFunctionCode.ReadHoldingRegisters,
                                Address = 0,
                                DataType = RegisterDataType.Float32,
                            },
                            new SimulatedPointConfig
                            {
                                UnitId = 1,
                                FunctionCode = ModbusFunctionCode.ReadHoldingRegisters,
                                Address = 0,
                                DataType = RegisterDataType.UInt16,
                            },
                            new SimulatedPointConfig
                            {
                                UnitId = 1,
                                FunctionCode = ModbusFunctionCode.ReadCoils,
                                Address = 5,
                                DataType = RegisterDataType.Bool,
                            },
                        ],
                        Slaves =
                        [
                            new SimulatedSlaveStorageConfig
                            {
                                UnitId = 1,
                                HoldingRegisterValues = new Dictionary<ushort, ushort> { [3] = 42 },
                                CoilValues = new Dictionary<ushort, bool> { [6] = true },
                                InputRegisterValues = new Dictionary<ushort, ushort> { [5] = 7 },
                                DiscreteInputValues = new Dictionary<ushort, bool> { [2] = true },
                            },
                            new SimulatedSlaveStorageConfig { UnitId = 2 },
                        ],
                    },
                    new SimulatedServerConfig
                    {
                        Name = "PLC-B",
                        Protocol = ModbusTransport.Rtu,
                        PortName = "COM4",
                        BaudRate = 19200,
                        Parity = SerialParity.Even,
                        StopBits = SerialStopBits.Two,
                    },
                ],
            },
        };

        PollerProjectStore.Save(project, _path);
        var loaded = PollerProjectStore.Load(_path);

        Assert.Equal(2, loaded.Simulator.Servers.Count);
        var serverA = loaded.Simulator.Servers[0];
        Assert.Equal("PLC-A", serverA.Name);
        Assert.Equal(["产线A", "台架"], serverA.Tags);
        Assert.Equal(ModbusTransport.Tcp, serverA.Protocol);
        Assert.Equal(502, serverA.Port);
        Assert.Equal("127.0.0.1", serverA.Host);
        Assert.Equal(RegisterWordOrder.BADC, serverA.WordOrder);

        Assert.Equal(3, serverA.Points.Count);
        Assert.Equal("温度", serverA.Points[0].Name);
        Assert.Equal((byte)1, serverA.Points[0].UnitId);
        Assert.Equal(ModbusFunctionCode.ReadHoldingRegisters, serverA.Points[0].FunctionCode);
        Assert.Equal((ushort)0, serverA.Points[0].Address);
        Assert.Equal(RegisterDataType.Float32, serverA.Points[0].DataType);
        Assert.Equal(RegisterDataType.UInt16, serverA.Points[1].DataType);
        Assert.Equal(ModbusFunctionCode.ReadCoils, serverA.Points[2].FunctionCode);
        Assert.Equal((ushort)5, serverA.Points[2].Address);

        Assert.Equal(2, serverA.Slaves.Count);
        Assert.Equal((byte)2, serverA.Slaves[1].UnitId);
        Assert.Equal((ushort)42, serverA.Slaves[0].HoldingRegisterValues[3]);
        Assert.True(serverA.Slaves[0].CoilValues[6]);
        Assert.Equal((ushort)7, serverA.Slaves[0].InputRegisterValues[5]);
        Assert.True(serverA.Slaves[0].DiscreteInputValues[2]);

        var serverB = loaded.Simulator.Servers[1];
        Assert.Equal(ModbusTransport.Rtu, serverB.Protocol);
        Assert.Equal("COM4", serverB.PortName);
        Assert.Equal(19200, serverB.BaudRate);
        Assert.Equal(SerialParity.Even, serverB.Parity);
        Assert.Equal(SerialStopBits.Two, serverB.StopBits);

        // 枚举序列化为字符串，便于手工编辑
        var json = File.ReadAllText(_path);
        Assert.Contains("Tcp", json);
        Assert.Contains("Rtu", json);
        Assert.Contains("BADC", json);
        Assert.Contains("COM4", json);
        Assert.Contains("ReadHoldingRegisters", json);
    }

    [Fact]
    public void Load_V2区段格式工程按门禁丢弃虚拟PLC()
    {
        const string v1Json = """
            {
              "SchemaVersion": 2,
              "Connections": [],
              "Simulator": {
                "Servers": [
                  { "Name": "OLD", "Protocol": "Tcp", "Port": 502,
                    "Slaves": [ { "UnitId": 1, "Segments": [ { "FunctionCode": "ReadHoldingRegisters", "Start": 0, "Count": 10 } ] } ] }
                ]
              },
              "Log": { "MinimumLevel": "Information", "HexValuesEnabled": false }
            }
            """;
        File.WriteAllText(_path, v1Json);

        var loaded = PollerProjectStore.Load(_path);

        Assert.Empty(loaded.Simulator.Servers);
    }

    [Fact]
    public void Load_旧格式工程缺模拟器节点时回退为空虚拟PLC()
    {
        const string legacyJson = """
            {
              "SchemaVersion": 2,
              "Connections": [],
              "Log": { "MinimumLevel": "Information", "HexValuesEnabled": false }
            }
            """;
        File.WriteAllText(_path, legacyJson);

        var loaded = PollerProjectStore.Load(_path);

        Assert.Empty(loaded.Simulator.Servers);
    }

    [Fact]
    public void Save与Load_往返保留网络调试会话配置()
    {
        var project = new PollerProject
        {
            SocketSessions =
            [
                new SocketSessionConfig
                {
                    Name = "设备A",
                    Group = "测试组",
                    Settings = new SocketSessionSettings
                    {
                        Kind = SocketSessionKind.TcpServer,
                        Host = "0.0.0.0",
                        Port = 9000,
                        UseHex = true,
                        ChecksumMode = SendChecksumMode.Crc16Modbus,
                        TerminatorMode = SendTerminatorMode.Crlf,
                        CustomSuffix = "AA 55",
                    },
                    PresetMessages = [new SocketPresetMessageConfig
                    {
                        Name = "心跳",
                        Content = "01 02",
                        UseHex = true,
                        ScriptType = DebugScriptType.Timed,
                        Enabled = true,
                        IntervalMilliseconds = 1000,
                    }],
                },
                new SocketSessionConfig
                {
                    Name = "设备B",
                    Settings = new SocketSessionSettings
                    {
                        Kind = SocketSessionKind.Udp,
                        LocalHost = "127.0.0.1",
                        LocalPort = 9001,
                        RemoteHost = "192.168.1.10",
                        RemotePort = 9002,
                    },
                },
            ],
        };

        PollerProjectStore.Save(project, _path);
        var loaded = PollerProjectStore.Load(_path);

        Assert.Equal(2, loaded.SocketSessions.Count);
        var first = loaded.SocketSessions[0];
        Assert.Equal("设备A", first.Name);
        Assert.Equal("测试组", first.Group);
        Assert.Equal(SocketSessionKind.TcpServer, first.Settings.Kind);
        Assert.Equal("0.0.0.0", first.Settings.Host);
        Assert.Equal(9000, first.Settings.Port);
        Assert.True(first.Settings.UseHex);
        Assert.Equal(SendChecksumMode.Crc16Modbus, first.Settings.ChecksumMode);
        Assert.Equal(SendTerminatorMode.Crlf, first.Settings.TerminatorMode);
        Assert.Equal("AA 55", first.Settings.CustomSuffix);
        var message = Assert.Single(first.PresetMessages);
        Assert.Equal("心跳", message.Name);
        Assert.Equal("01 02", message.Content);
        Assert.True(message.UseHex);
        Assert.Equal(DebugScriptType.Timed, message.ScriptType);
        Assert.True(message.Enabled);
        Assert.Equal(1000, message.IntervalMilliseconds);

        var second = loaded.SocketSessions[1];
        Assert.Equal(SocketSessionKind.Udp, second.Settings.Kind);
        Assert.Equal(9002, second.Settings.RemotePort);

        // 枚举序列化为字符串，便于手工编辑
        var json = File.ReadAllText(_path);
        Assert.Contains("TcpServer", json);
        Assert.Contains("Udp", json);
    }

    [Fact]
    public void Load_旧版工程缺网络调试区段时回退为空会话列表()
    {
        const string legacyJson = """
            {
              "SchemaVersion": 5,
              "Connections": [],
              "Log": { "MinimumLevel": "Information", "HexValuesEnabled": false }
            }
            """;
        File.WriteAllText(_path, legacyJson);

        var loaded = PollerProjectStore.Load(_path);

        Assert.Empty(loaded.SocketSessions);
    }


    [Fact]

    public void Save与Load_往返保留自动回复匹配增强字段()

    {

        var project = new PollerProject

        {

            SocketSessions =

            [

                new SocketSessionConfig

                {

                    Name = "设备A",

                    PresetMessages = [new SocketPresetMessageConfig

                    {

                        Name = "应答",

                        Content = "{1} {2} 05 06",

                        UseHex = true,

                        ScriptType = DebugScriptType.AutoReply,

                        Enabled = true,

                        MatchType = DebugMatchType.Prefix,

                        MatchPattern = "01",

                        GroupMatchRules = "1=01, 3=03",

                        MatchLengthEnabled = true,

                        MatchLength = 4,

                    }],

                },

            ],

        };



        PollerProjectStore.Save(project, _path);

        var loaded = PollerProjectStore.Load(_path);



        var message = Assert.Single(loaded.SocketSessions[0].PresetMessages);

        Assert.Equal(DebugScriptType.AutoReply, message.ScriptType);

        Assert.Equal("1=01, 3=03", message.GroupMatchRules);

        Assert.True(message.MatchLengthEnabled);

        Assert.Equal(4, message.MatchLength);

    }



    [Fact]

    public void Load_旧版脚本缺匹配增强字段时使用默认值()

    {

        const string legacyJson = """

            {

              "SchemaVersion": 5,

              "Connections": [],

              "Log": { "MinimumLevel": "Information", "HexValuesEnabled": false },

              "SocketSessions": [

                {

                  "Name": "设备A",

                  "PresetMessages": [

                    {

                      "Name": "应答",

                      "Content": "01",

                      "UseHex": true,

                      "ScriptType": "AutoReply",

                      "Enabled": true

                    }

                  ]

                }

              ]

            }

            """;

        File.WriteAllText(_path, legacyJson);



        var loaded = PollerProjectStore.Load(_path);



        var message = Assert.Single(loaded.SocketSessions[0].PresetMessages);

        Assert.Equal(string.Empty, message.GroupMatchRules);

        Assert.False(message.MatchLengthEnabled);

        Assert.Equal(0, message.MatchLength);

    }

    [Fact]
    public void Save与Load_串口会话配置及脚本字段完整往返()
    {
        var project = new PollerProject
        {
            SerialSessions =
            [
                new SerialSessionConfig
                {
                    Name = "温控表485",
                    Group = "车间A",
                    Settings = new SerialSessionSettings
                    {
                        PortName = "COM3",
                        BaudRate = 9600,
                        DataBits = 8,
                        Parity = SerialPortParity.Even,
                        StopBits = SerialPortStopBits.One,
                        Handshake = SerialHandshake.RequestToSend,
                        DtrEnable = true,
                        UseHex = true,
                        TextEncoding = TextEncodingKind.Gbk,
                        FrameMode = SerialFrameMode.Timeout,
                        FrameTimeoutMilliseconds = 35,
                        AutoReconnect = true,
                        ReconnectIntervalMilliseconds = 1500,
                        ChecksumMode = SendChecksumMode.Crc16Modbus,
                        TerminatorMode = SendTerminatorMode.None,
                    },
                    PresetMessages =
                    [
                        new SocketPresetMessageConfig
                        {
                            Name = "应答温度",
                            Content = "01 03 02 00 FA",
                            UseHex = true,
                            ScriptType = DebugScriptType.AutoReply,
                            Enabled = true,
                            GroupMatchRules = "1=01, 2=03",
                            MatchLengthEnabled = true,
                            MatchLength = 8,
                            ChecksumMode = SendChecksumMode.Crc16Modbus,
                            ReplyDelayMilliseconds = 50,
                        },
                    ],
                },
            ],
        };

        PollerProjectStore.Save(project, _path);
        var loaded = PollerProjectStore.Load(_path);

        var session = Assert.Single(loaded.SerialSessions);
        Assert.Equal("温控表485", session.Name);
        Assert.Equal("车间A", session.Group);
        Assert.Equal("COM3", session.Settings.PortName);
        Assert.Equal(9600, session.Settings.BaudRate);
        Assert.Equal(SerialPortParity.Even, session.Settings.Parity);
        Assert.Equal(TextEncodingKind.Gbk, session.Settings.TextEncoding);
        Assert.Equal(35, session.Settings.FrameTimeoutMilliseconds);
        Assert.True(session.Settings.AutoReconnect);
        var script = Assert.Single(session.PresetMessages);
        Assert.Equal(50, script.ReplyDelayMilliseconds);
        Assert.Equal("1=01, 2=03", script.GroupMatchRules);
    }

    [Fact]
    public void Load_旧版工程缺少SerialSessions字段时默认为空列表()
    {
        const string legacyJson = """
            {
              "SchemaVersion": 5,
              "Connections": [],
              "SocketSessions": []
            }
            """;
        File.WriteAllText(_path, legacyJson);

        var loaded = PollerProjectStore.Load(_path);

        Assert.NotNull(loaded.SerialSessions);
        Assert.Empty(loaded.SerialSessions);
    }
}
