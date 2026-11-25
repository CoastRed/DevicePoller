using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using Xunit;

namespace DevicePoller.Core.Tests.Configuration;

public sealed class SimulatedPointScriptConfigTests : IDisposable
{
    #region 字段与生命周期

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"DevicePollerPointScript_{Guid.NewGuid():N}.json");

    public void Dispose()
    {
        if (File.Exists(_path))
        {
            File.Delete(_path);
        }
    }

    #endregion

    #region 工程持久化

    [Fact]
    public void 默认工程使用点位脚本模型v5()
    {
        Assert.Equal(5, new PollerProject().SchemaVersion);
    }

    [Fact]
    public void Save与Load_随机脚本与触发流程完整往返()
    {
        var project = new PollerProject
        {
            Simulator = new SimulatorConfig
            {
                Servers =
                [
                    new SimulatedServerConfig
                    {
                        Name = "PLC-P",
                        Points =
                        [
                            new SimulatedPointConfig
                            {
                                UnitId = 2,
                                Name = "启动",
                                Address = 10,
                                Script = new SimulatedPointScriptConfig
                                {
                                    RandomChange = new SimulatorRandomChangeConfig
                                    {
                                        Enabled = true,
                                        Mode = SimulatorRandomChangeMode.Values,
                                        IntervalMilliseconds = 1000,
                                        GivenValuesText = "11, 22, 33",
                                        MinValueText = "-1.5",
                                        MaxValueText = "2.5",
                                        TrueProbabilityPercent = 80,
                                    },
                                    TriggerScripts =
                                    [
                                        new SimulatedPointTriggerScriptConfig
                                        {
                                            Name = "启动流程",
                                            Enabled = false,
                                            Operator = SimulatorComparisonOperator.Equal,
                                            ValueText = "1",
                                            Steps =
                                            [
                                                new SimulatedPointStepConfig
                                                {
                                                    StepType = SimulatorPointStepType.Write,
                                                    TargetUnitId = 2,
                                                    TargetFunctionCode = ModbusFunctionCode.ReadHoldingRegisters,
                                                    TargetDataType = RegisterDataType.Float32,
                                                    TargetAddress = 12,
                                                    ValueExpression = "{value} * 2",
                                                },
                                                new SimulatedPointStepConfig
                                                {
                                                    StepType = SimulatorPointStepType.Delay,
                                                    DelayMilliseconds = 1000,
                                                },
                                                new SimulatedPointStepConfig
                                                {
                                                    StepType = SimulatorPointStepType.Write,
                                                    TargetUnitId = 2,
                                                    TargetFunctionCode = ModbusFunctionCode.ReadCoils,
                                                    TargetDataType = RegisterDataType.Bool,
                                                    TargetAddress = 3,
                                                    ValueExpression = "True",
                                                },
                                            ],
                                        },
                                    ],
                                },
                            },
                        ],
                    },
                ],
            },
        };

        PollerProjectStore.Save(project, _path);
        var loaded = PollerProjectStore.Load(_path);
        var point = Assert.Single(loaded.Simulator.Servers.Single().Points);
        var script = point.Script;

        Assert.NotNull(script);
        Assert.Equal(5, loaded.SchemaVersion);
        var random = script!.RandomChange;
        Assert.NotNull(random);
        Assert.True(random!.Enabled);
        Assert.Equal(SimulatorRandomChangeMode.Values, random.Mode);
        Assert.Equal("11, 22, 33", random.GivenValuesText);
        Assert.Equal(1000, random.IntervalMilliseconds);
        Assert.Equal("-1.5", random.MinValueText);
        Assert.Equal("2.5", random.MaxValueText);
        Assert.Equal(80, random.TrueProbabilityPercent);

        var trigger = Assert.Single(script.TriggerScripts);
        Assert.Equal("启动流程", trigger.Name);
        Assert.False(trigger.Enabled);
        Assert.Equal(SimulatorComparisonOperator.Equal, trigger.Operator);
        Assert.Equal("1", trigger.ValueText);
        Assert.Equal(3, trigger.Steps.Count);

        Assert.Equal(SimulatorPointStepType.Write, trigger.Steps[0].StepType);
        Assert.Equal((ushort)12, trigger.Steps[0].TargetAddress);
        Assert.Equal("{value} * 2", trigger.Steps[0].ValueExpression);
        Assert.Equal(SimulatorPointStepType.Delay, trigger.Steps[1].StepType);
        Assert.Equal(1000, trigger.Steps[1].DelayMilliseconds);
        Assert.Equal(SimulatorPointStepType.Write, trigger.Steps[2].StepType);
        Assert.Equal("True", trigger.Steps[2].ValueExpression);
    }

    [Fact]
    public void Load_v4触发规则自动迁移为步骤流()
    {
        const string json = """
        {
          "SchemaVersion": 4,
          "Simulator": {
            "Servers": [
              {
                "Name": "PLC-P",
                "Points": [
                  {
                    "UnitId": 2,
                    "Name": "启动",
                    "FunctionCode": "ReadHoldingRegisters",
                    "Address": 10,
                    "DataType": "UInt16",
                    "Script": {
                      "Triggers": [
                        {
                          "Operator": "Equal",
                          "ValueText": "1",
                          "DelayMilliseconds": 1000,
                          "Actions": [
                            {
                              "TargetUnitId": 2,
                              "TargetFunctionCode": "ReadHoldingRegisters",
                              "TargetDataType": "UInt16",
                              "TargetAddress": 12,
                              "ValueExpression": "{value} * 2"
                            }
                          ]
                        }
                      ]
                    }
                  }
                ],
                "Slaves": []
              }
            ],
            "WriteScripts": []
          }
        }
        """;
        File.WriteAllText(_path, json);

        var loaded = PollerProjectStore.Load(_path);
        var script = loaded.Simulator.Servers.Single().Points.Single().Script;

        Assert.NotNull(script);
        Assert.Equal(5, loaded.SchemaVersion);
        Assert.Null(script!.Triggers);
        var trigger = Assert.Single(script.TriggerScripts);
        Assert.Equal("1", trigger.ValueText);
        Assert.Equal(2, trigger.Steps.Count);
        Assert.Equal(SimulatorPointStepType.Delay, trigger.Steps[0].StepType);
        Assert.Equal(1000, trigger.Steps[0].DelayMilliseconds);
        Assert.Equal(SimulatorPointStepType.Write, trigger.Steps[1].StepType);
        Assert.Equal("{value} * 2", trigger.Steps[1].ValueExpression);
    }

    [Fact]
    public void Save_无脚本时不写入Script属性()
    {
        var project = new PollerProject();
        PollerProjectStore.Save(project, _path);

        var text = File.ReadAllText(_path);
        Assert.DoesNotContain("\"Script\"", text, StringComparison.Ordinal);
    }

    #endregion
}


