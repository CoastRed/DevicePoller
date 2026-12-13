using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using Xunit;
using DevicePoller.Core.Modbus.Simulator;

namespace DevicePoller.Core.Tests.Modbus.Simulator;

public sealed class SimulatorPointScriptEngineTests
{
    #region 触发流程

    [Fact]
    public void 触发流程_先写入再延迟写入()
    {
        var test = CreateTest([
            Point("源", 1, RegisterDataType.UInt16, new SimulatedPointScriptConfig
            {
                TriggerScripts =
                [
                    Trigger("1",
                        WriteStep(2, "2"),
                        DelayStep(1000),
                        WriteStep(3, "{value} * 5")),
                ],
            }),
        ], now: TestTime);

        test.Handle(1, 0, 1);

        Assert.Equal(2m, test.Values[Key(2, RegisterDataType.UInt16)]);
        Assert.Equal(0m, test.Values[Key(3, RegisterDataType.UInt16)]);

        test.Engine.Tick(TestTime.AddMilliseconds(999));
        Assert.Equal(0m, test.Values[Key(3, RegisterDataType.UInt16)]);

        test.Engine.Tick(TestTime.AddMilliseconds(1000));
        Assert.Equal(5m, test.Values[Key(3, RegisterDataType.UInt16)]);
    }

    [Fact]
    public void 触发流程_计算固定使用触发值()
    {
        var test = CreateTest([
            Point("源", 1, RegisterDataType.UInt16, new SimulatedPointScriptConfig
            {
                TriggerScripts =
                [
                    Trigger("1",
                        WriteStep(2, "2"),
                        DelayStep(1000),
                        WriteStep(3, "{value} * 5")),
                ],
            }),
        ], now: TestTime);

        test.Handle(1, 0, 1);
        test.Handle(1, 1, 7);
        test.Engine.Tick(TestTime.AddMilliseconds(1000));

        Assert.Equal(5m, test.Values[Key(3, RegisterDataType.UInt16)]);
    }

    [Fact]
    public void 触发流程_运行中重复命中不重启()
    {
        var test = CreateTest([
            Point("源", 1, RegisterDataType.UInt16, new SimulatedPointScriptConfig
            {
                TriggerScripts =
                [
                    CreateGreaterTrigger(
                        WriteStep(2, "2"),
                        DelayStep(1000),
                        WriteStep(3, "{value} * 5")),
                ],
            }),
        ], now: TestTime);

        test.Handle(1, 0, 1);
        test.Handle(1, 1, 7);
        test.Engine.Tick(TestTime.AddMilliseconds(1000));

        Assert.Equal(2m, test.Values[Key(2, RegisterDataType.UInt16)]);
        Assert.Equal(5m, test.Values[Key(3, RegisterDataType.UInt16)]);
    }

    [Fact]
    public void 触发流程_任一写入无效时不执行()
    {
        var test = CreateTest([
            Point("源", 1, RegisterDataType.UInt16, new SimulatedPointScriptConfig
            {
                TriggerScripts =
                [
                    Trigger("1",
                        WriteStep(2, "2"),
                        WriteStep(3, "999999")),
                ],
            }),
        ], now: TestTime);

        test.Handle(1, 0, 1);

        Assert.Equal(0m, test.Values[Key(2, RegisterDataType.UInt16)]);
        Assert.Equal(0m, test.Values[Key(3, RegisterDataType.UInt16)]);
        Assert.NotNull(test.Failure);
    }

    [Fact]
    public void 值未变化时不触发()
    {
        var test = CreateTest([
            Point("源", 1, RegisterDataType.UInt16, new SimulatedPointScriptConfig
            {
                TriggerScripts = [Trigger("1", WriteStep(1, "{value} * 2"))],
            }),
        ], now: TestTime);

        test.Values[Key(1, RegisterDataType.UInt16)] = 1m;
        test.Handle(1, 1, 1);

        Assert.Equal(1m, test.Values[Key(1, RegisterDataType.UInt16)]);
    }

    [Fact]
    public void 禁用流程_不触发()
    {
        var test = CreateTest([
            Point("源", 1, RegisterDataType.UInt16, new SimulatedPointScriptConfig
            {
                TriggerScripts =
                [
                    new SimulatedPointTriggerScriptConfig
                    {
                        Name = "停用",
                        Enabled = false,
                        ValueText = "1",
                        Steps = [WriteStep(2, "2")],
                    },
                ],
            }),
        ], now: TestTime);

        test.Handle(1, 0, 1);

        Assert.Equal(0m, test.Values[Key(2, RegisterDataType.UInt16)]);
    }

    [Fact]
    public void 多条流程_可独立执行()
    {
        var test = CreateTest([
            Point("源", 1, RegisterDataType.UInt16, new SimulatedPointScriptConfig
            {
                TriggerScripts =
                [
                    Trigger("1", WriteStep(2, "2")),
                    CreateGreaterTrigger(WriteStep(3, "3")),
                ],
            }),
        ], now: TestTime);

        test.Handle(1, 0, 1);

        Assert.Equal(2m, test.Values[Key(2, RegisterDataType.UInt16)]);
        Assert.Equal(3m, test.Values[Key(3, RegisterDataType.UInt16)]);
    }

    #endregion

    [Fact]
    public void 给定值随机_只在给定信息中变化()
    {
        var test = CreateTest([
            Point("源", 1, RegisterDataType.UInt16, new SimulatedPointScriptConfig
            {
                RandomChange = new SimulatorRandomChangeConfig
                {
                    Enabled = true,
                    Mode = SimulatorRandomChangeMode.Values,
                    IntervalMilliseconds = 100,
                    GivenValuesText = "11, 22, 33",
                },
            }),
        ], now: TestTime, seed: 1234);

        for (var i = 1; i <= 5; i++)
        {
            test.Engine.Tick(TestTime.AddMilliseconds(100 * i));
            Assert.Contains(test.Values[Key(1, RegisterDataType.UInt16)], new decimal[] { 11m, 22m, 33m });
        }
    }

    [Fact]
    public void 给定值随机_给定信息无效时不写入()
    {
        var test = CreateTest([
            Point("源", 1, RegisterDataType.UInt16, new SimulatedPointScriptConfig
            {
                RandomChange = new SimulatorRandomChangeConfig
                {
                    Enabled = true,
                    Mode = SimulatorRandomChangeMode.Values,
                    IntervalMilliseconds = 100,
                    GivenValuesText = "1,abc",
                },
            }),
        ], now: TestTime);

        test.Engine.Tick(TestTime.AddMilliseconds(100));

        Assert.Equal(0m, test.Values[Key(1, RegisterDataType.UInt16)]);
        Assert.NotNull(test.Failure);
    }

    #region 随机变化

    [Fact]
    public void 随机变化_按间隔生成并保持在区间内()
    {
        var test = CreateTest([
            Point("源", 1, RegisterDataType.UInt16, new SimulatedPointScriptConfig
            {
                RandomChange = new SimulatorRandomChangeConfig
                {
                    Enabled = true,
                    IntervalMilliseconds = 100,
                    MinValueText = "1",
                    MaxValueText = "3",
                },
            }),
        ], now: TestTime, seed: 1234);

        test.Engine.Tick(TestTime.AddMilliseconds(99));
        Assert.Equal(0m, test.Values[Key(1, RegisterDataType.UInt16)]);

        test.Engine.Tick(TestTime.AddMilliseconds(100));
        var value = test.Values[Key(1, RegisterDataType.UInt16)];
        Assert.InRange(value, 1m, 3m);
    }

    #endregion

    #region 测试辅助

    private static readonly DateTimeOffset TestTime = new(2026, 11, 24, 10, 0, 0, TimeSpan.Zero);

    private static SimulatorPointKey Key(int address, RegisterDataType type)
        => new(2, ModbusFunctionCode.ReadHoldingRegisters, type, (ushort)address);

    private static SimulatedPointScriptDefinition Point(
        string name,
        int address,
        RegisterDataType type,
        SimulatedPointScriptConfig script)
        => new(Key(address, type), script) { Name = name };

    private static SimulatedPointTriggerScriptConfig CreateGreaterTrigger(params SimulatedPointStepConfig[] steps)
        => new()
        {
            Operator = SimulatorComparisonOperator.GreaterThanOrEqual,
            ValueText = "1",
            Steps = [.. steps],
        };

    private static SimulatedPointTriggerScriptConfig Trigger(string value, params SimulatedPointStepConfig[] steps)
        => new()
        {
            ValueText = value,
            Steps = [.. steps],
        };

    private static SimulatedPointStepConfig WriteStep(int address, string expression)
        => new()
        {
            StepType = SimulatorPointStepType.Write,
            TargetUnitId = 2,
            TargetFunctionCode = ModbusFunctionCode.ReadHoldingRegisters,
            TargetDataType = RegisterDataType.UInt16,
            TargetAddress = (ushort)address,
            ValueExpression = expression,
        };

    private static SimulatedPointStepConfig DelayStep(int milliseconds)
        => new()
        {
            StepType = SimulatorPointStepType.Delay,
            DelayMilliseconds = milliseconds,
        };

    private static TestRuntimeHost CreateTest(
        IReadOnlyList<SimulatedPointScriptDefinition> definitions,
        DateTimeOffset now,
        int seed = 100)
    {
        var runtime = new TestRuntime();
        var engine = new SimulatorPointScriptEngine(runtime, definitions, new Random(seed));
        runtime.Cascade = (key, oldValue, newValue, depth) => engine.HandleValueChanged(key, oldValue, newValue, TestTime, depth);
        engine.Start(now);
        return new TestRuntimeHost(runtime, engine);
    }

    private sealed record TestRuntimeHost(TestRuntime Runtime, SimulatorPointScriptEngine Engine)
    {
        public Dictionary<SimulatorPointKey, decimal> Values => Runtime.Values;

        public string? Failure => Runtime.Failure;

        public void Handle(int address, decimal oldValue, decimal newValue)
            => Engine.HandleValueChanged(
                Key(address, RegisterDataType.UInt16),
                oldValue,
                newValue,
                TestTime,
                0);
    }

    private sealed class TestRuntime : ISimulatorPointScriptRuntime
    {
        public Dictionary<SimulatorPointKey, decimal> Values { get; } = new();

        public TestRuntime()
        {
            foreach (var address in new ushort[] { 1, 2, 3 })
            {
                Values[new SimulatorPointKey(
                    2,
                    ModbusFunctionCode.ReadHoldingRegisters,
                    RegisterDataType.UInt16,
                    address)] = 0m;
            }
        }

        public string? Failure { get; private set; }

        public bool IsRunning => true;

        public Action<SimulatorPointKey, decimal, decimal, int>? Cascade { get; set; }

        public bool TryGetPoint(SimulatorPointKey key, out SimulatorScriptPointSnapshot point)
        {
            point = new SimulatorScriptPointSnapshot(key, Values.TryGetValue(key, out var value) ? value : 0m);
            return Values.ContainsKey(key);
        }

        public bool CanWritePoint(SimulatorPointKey key, decimal value)
            => Values.ContainsKey(key)
               && key.DataType is RegisterDataType.UInt16
               && value is >= ushort.MinValue and <= ushort.MaxValue;

        public bool TryWritePoint(SimulatorPointKey key, decimal value, out decimal oldValue, out decimal newValue)
        {
            oldValue = Values[key];
            newValue = value;
            Values[key] = value;
            return true;
        }

        public void ReportFailure(string message) => Failure = message;

        public void RaiseChanged()
        {
        }

        public void OnScriptChanged(SimulatorPointKey key, decimal oldValue, decimal newValue, int depth)
            => Cascade?.Invoke(key, oldValue, newValue, depth);
    }

    #endregion
}


