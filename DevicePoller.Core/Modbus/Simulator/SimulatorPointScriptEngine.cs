using System.Globalization;
using DevicePoller.Core.Configuration;

namespace DevicePoller.Core.Modbus.Simulator;

/// <summary>脚本引擎使用的源点位与脚本配置</summary>
public sealed record SimulatedPointScriptDefinition(SimulatorPointKey Source, SimulatedPointScriptConfig Script)
{
    /// <summary>源点位名称（仅用于错误提示）</summary>
    public string Name { get; init; } = string.Empty;
}

/// <summary>
/// 点位脚本运行核心：长期随机脚本、触发式同步流程、级联深度限制。
/// 触发流程在命中时整体预校验，随后按 Write/Delay 步骤顺序执行
/// </summary>
public sealed class SimulatorPointScriptEngine
{
    #region 字段与构造

    /// <summary>脚本写入导致值变化；宿主继续触发目标点位自身规则</summary>
    public event Action<SimulatorPointKey, decimal, decimal, int>? ScriptValueChanged;

    private const int MaxCascadeDepth = 16;
    private const int MaxDelayMilliseconds = 3600000;
    private readonly object _sync = new();
    private readonly ISimulatorPointScriptRuntime _runtime;
    private readonly List<SimulatedPointScriptDefinition> _definitions;
    private readonly Random _random;
    private readonly Dictionary<(SimulatorPointKey Source, SimulatedPointTriggerScriptConfig Trigger), ActiveFlow> _activeFlows = [];
    private readonly Dictionary<SimulatorPointKey, DateTimeOffset> _nextRandomAt = [];
    private bool _isStarted;

    public SimulatorPointScriptEngine(
        ISimulatorPointScriptRuntime runtime,
        IEnumerable<SimulatedPointScriptDefinition> definitions,
        Random? random = null)
    {
        _runtime = runtime;
        _definitions = [.. definitions];
        _random = random ?? Random.Shared;
    }

    #endregion

    #region 生命周期

    /// <summary>启动脚本运行时：清除旧流程并初始化随机下一次变化时间</summary>
    public void Start(DateTimeOffset now)
    {
        lock (_sync)
        {
            _isStarted = true;
            _activeFlows.Clear();
            _nextRandomAt.Clear();
            foreach (var definition in _definitions)
            {
                var random = definition.Script.RandomChange;
                if (random?.Enabled == true)
                {
                    _nextRandomAt[definition.Source] = now.AddMilliseconds(random.IntervalMilliseconds);
                }
            }
        }
    }

    /// <summary>停止脚本运行时并取消全部未完成流程</summary>
    public void Stop()
    {
        lock (_sync)
        {
            _isStarted = false;
            _activeFlows.Clear();
            _nextRandomAt.Clear();
        }
    }

    #endregion

    #region 值变化与定时

    /// <summary>处理源点位实际值变化；旧值等于新值时不触发</summary>
    public void HandleValueChanged(
        SimulatorPointKey source,
        decimal oldValue,
        decimal newValue,
        DateTimeOffset now,
        int cascadeDepth = 0)
    {
        if (oldValue == newValue || cascadeDepth >= MaxCascadeDepth)
        {
            return;
        }

        lock (_sync)
        {
            if (!_isStarted || !_runtime.IsRunning)
            {
                return;
            }

            foreach (var definition in _definitions.Where(d => d.Source == source))
            {
                foreach (var trigger in definition.Script.TriggerScripts.Where(trigger => trigger.Enabled))
                {
                    var flowKey = (definition.Source, trigger);
                    if (_activeFlows.ContainsKey(flowKey) || !MatchesCondition(definition.Source, trigger, newValue))
                    {
                        continue;
                    }

                    StartFlow(flowKey, definition, trigger, newValue, now, cascadeDepth);
                }
            }
        }
    }

    /// <summary>处理到期流程步骤和随机变化</summary>
    public void Tick(DateTimeOffset now)
    {
        lock (_sync)
        {
            if (!_isStarted || !_runtime.IsRunning)
            {
                return;
            }

            foreach (var flow in _activeFlows.Values
                         .Where(flow => flow.Waiting && flow.DueAt <= now)
                         .OrderBy(flow => flow.DueAt)
                         .ToArray())
            {
                AdvanceFlow(flow, now, flow.Depth);
            }

            foreach (var definition in _definitions)
            {
                if (!_nextRandomAt.TryGetValue(definition.Source, out var dueAt) || dueAt > now)
                {
                    continue;
                }

                var random = definition.Script.RandomChange!;
                _nextRandomAt[definition.Source] = now.AddMilliseconds(random.IntervalMilliseconds);
                GenerateRandomValue(definition, random);
            }
        }
    }

    #endregion

    #region 触发流程

    private bool MatchesCondition(SimulatorPointKey source, SimulatedPointTriggerScriptConfig trigger, decimal value)
    {
        if (!TryParseTypedNumber(trigger.ValueText, source.DataType, out var expected))
        {
            _runtime.ReportFailure(string.IsNullOrWhiteSpace(trigger.ValueText)
                ? "触发条件值无效"
                : $"触发条件值无效：{trigger.ValueText}");
            return false;
        }

        return trigger.Operator switch
        {
            SimulatorComparisonOperator.Equal => value == expected,
            SimulatorComparisonOperator.NotEqual => value != expected,
            SimulatorComparisonOperator.GreaterThan => value > expected,
            SimulatorComparisonOperator.GreaterThanOrEqual => value >= expected,
            SimulatorComparisonOperator.LessThan => value < expected,
            _ => value <= expected,
        };
    }

    private void StartFlow(
        (SimulatorPointKey Source, SimulatedPointTriggerScriptConfig Trigger) flowKey,
        SimulatedPointScriptDefinition definition,
        SimulatedPointTriggerScriptConfig trigger,
        decimal sourceValue,
        DateTimeOffset now,
        int cascadeDepth)
    {
        if (!PrepareSteps(trigger, sourceValue, out var steps, out var error))
        {
            _runtime.ReportFailure(error);
            return;
        }

        var flow = new ActiveFlow(definition, trigger, sourceValue, steps, cascadeDepth);
        _activeFlows[flowKey] = flow;
        AdvanceFlow(flow, now, cascadeDepth);
    }

    /// <summary>整体预校验所有写入步骤；流程启动后按顺序执行</summary>
    private bool PrepareSteps(
        SimulatedPointTriggerScriptConfig trigger,
        decimal sourceValue,
        out List<PreparedStep> steps,
        out string error)
    {
        steps = [];
        error = string.Empty;
        if (trigger.Steps.Count == 0)
        {
            error = "触发流程没有步骤";
            return false;
        }

        var hasWrite = false;
        foreach (var step in trigger.Steps)
        {
            if (step.StepType == SimulatorPointStepType.Delay)
            {
                if (step.DelayMilliseconds is < 0 or > MaxDelayMilliseconds)
                {
                    error = $"延迟步骤超出范围：{step.DelayMilliseconds}";
                    return false;
                }

                steps.Add(new PreparedStep(SimulatorPointStepType.Delay, default, 0m, step.DelayMilliseconds));
                continue;
            }

            var key = new SimulatorPointKey(
                step.TargetUnitId,
                step.TargetFunctionCode,
                step.TargetDataType,
                step.TargetAddress);
            if (!_runtime.TryGetPoint(key, out _))
            {
                error = $"联动目标点位不存在：{step.TargetAddress}";
                return false;
            }

            decimal value;
            if (key.DataType == RegisterDataType.Bool)
            {
                if (!TryParseBool(step.ValueExpression, out var boolValue))
                {
                    error = $"Bool 动作值无效：{step.ValueExpression}";
                    return false;
                }

                value = boolValue ? 1m : 0m;
            }
            else
            {
                if (!SimulatorValueExpression.TryParse(step.ValueExpression, out var expression, out var parseError))
                {
                    error = parseError;
                    return false;
                }

                if (!expression.TryEvaluate(sourceValue, out value, out var evaluateError))
                {
                    error = evaluateError;
                    return false;
                }
            }

            if (!_runtime.CanWritePoint(key, value))
            {
                error = $"动作值超出目标类型范围：{value}";
                return false;
            }

            steps.Add(new PreparedStep(SimulatorPointStepType.Write, key, value, 0));
            hasWrite = true;
        }

        if (!hasWrite)
        {
            error = "触发流程至少需要一个写入步骤";
            return false;
        }

        return true;
    }

    /// <summary>立即执行连续写入，直到遇到延迟步骤或流程结束</summary>
    private void AdvanceFlow(ActiveFlow flow, DateTimeOffset now, int cascadeDepth)
    {
        while (flow.NextIndex < flow.Steps.Count)
        {
            var step = flow.Steps[flow.NextIndex];
            if (step.Type == SimulatorPointStepType.Delay)
            {
                if (flow.Waiting)
                {
                    flow.Waiting = false;
                    flow.NextIndex++;
                    continue;
                }

                flow.Waiting = true;
                flow.DueAt = now.AddMilliseconds(step.DelayMilliseconds);
                return;
            }


            flow.NextIndex++;
            if (!_runtime.TryGetPoint(step.Key, out var snapshot)
                || !_runtime.TryWritePoint(step.Key, step.Value, out var oldValue, out var newValue))
            {
                CompleteFlow(flow);
                _runtime.ReportFailure($"点位写入失败：{step.Key.Address}");
                return;
            }

            if (oldValue != newValue)
            {
                ScriptValueChanged?.Invoke(step.Key, oldValue, newValue, cascadeDepth + 1);
                _runtime.RaiseChanged();
            }
        }

        CompleteFlow(flow);
    }

    private void CompleteFlow(ActiveFlow flow)
    {
        var key = _activeFlows.FirstOrDefault(item => ReferenceEquals(item.Value, flow)).Key;
        if (key.Source != default || key.Trigger is not null)
        {
            _activeFlows.Remove(key);
        }
    }

    private sealed class ActiveFlow(
        SimulatedPointScriptDefinition definition,
        SimulatedPointTriggerScriptConfig trigger,
        decimal sourceValue,
        List<PreparedStep> steps,
        int depth)
    {
        public SimulatedPointScriptDefinition Definition { get; } = definition;
        public SimulatedPointTriggerScriptConfig Trigger { get; } = trigger;
        public decimal SourceValue { get; } = sourceValue;
        public List<PreparedStep> Steps { get; } = steps;
        public int Depth { get; } = depth;
        public int NextIndex { get; set; }
        public bool Waiting { get; set; }
        public DateTimeOffset DueAt { get; set; }
    }

    private sealed record PreparedStep(
        SimulatorPointStepType Type,
        SimulatorPointKey Key,
        decimal Value,
        int DelayMilliseconds);

    #endregion

    #region 随机值

    private void GenerateRandomValue(SimulatedPointScriptDefinition definition, SimulatorRandomChangeConfig random)
    {
        decimal value;
        if (random.Mode == SimulatorRandomChangeMode.Values)
        {
            if (!TryParseTypedValues(random.GivenValuesText, definition.Source.DataType, out var values) || values.Count == 0)
            {
                _runtime.ReportFailure("给定值随机信息无效");
                return;
            }

            value = values[_random.Next(values.Count)];
        }
        else if (definition.Source.DataType == RegisterDataType.Bool)
        {
            value = _random.Next(100) < random.TrueProbabilityPercent ? 1m : 0m;
        }
        else if (!TryParseTypedNumber(random.MinValueText, definition.Source.DataType, out var min)
                 || !TryParseTypedNumber(random.MaxValueText, definition.Source.DataType, out var max)
                 || min > max)
        {
            _runtime.ReportFailure("随机变化区间无效");
            return;
        }
        else
        {
            value = NextInRange(min, max, definition.Source.DataType);
        }

        if (!_runtime.TryGetPoint(definition.Source, out var snapshot)
            || !_runtime.CanWritePoint(definition.Source, value)
            || !_runtime.TryWritePoint(definition.Source, value, out var oldValue, out var newValue))
        {
            _runtime.ReportFailure("随机值写入失败");
            return;
        }

        if (oldValue != newValue)
        {
            ScriptValueChanged?.Invoke(definition.Source, oldValue, newValue, 0);
            _runtime.RaiseChanged();
        }
    }

    private decimal NextInRange(decimal min, decimal max, RegisterDataType type)
    {
        var range = max - min;
        var ratio = (decimal)_random.NextDouble();
        var value = min + range * ratio;

        return type is RegisterDataType.Int16
            or RegisterDataType.UInt16
            or RegisterDataType.Int32
            or RegisterDataType.UInt32
            or RegisterDataType.Int64
            or RegisterDataType.UInt64
            ? Math.Round(value, MidpointRounding.ToEven)
            : value;
    }

    #endregion

    #region 私有辅助

    private static bool TryParseBool(string? text, out bool value)
    {
        switch (text?.Trim().ToLowerInvariant())
        {
            case "0":
            case "false":
                value = false;
                return true;
            case "1":
            case "true":
                value = true;
                return true;
            default:
                value = false;
                return false;
        }
    }

    private static bool TryParseTypedValues(string? text, RegisterDataType type, out List<decimal> values)
    {
        values = [];
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        foreach (var item in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!TryParseTypedNumber(item, type, out var value))
            {
                values = [];
                return false;
            }

            values.Add(value);
        }

        return values.Count > 0;
    }

    private static bool TryParseTypedNumber(string? text, RegisterDataType type, out decimal value)
    {
        value = 0m;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        if (type == RegisterDataType.Bool)
        {
            if (!TryParseBool(text, out var boolValue))
            {
                return false;
            }

            value = boolValue ? 1m : 0m;
            return true;
        }

        var culture = CultureInfo.InvariantCulture;
        try
        {
            value = type switch
            {
                RegisterDataType.Int16 => short.Parse(text, culture),
                RegisterDataType.UInt16 => ushort.Parse(text, culture),
                RegisterDataType.Int32 => int.Parse(text, culture),
                RegisterDataType.UInt32 => uint.Parse(text, culture),
                RegisterDataType.Int64 => long.Parse(text, culture),
                RegisterDataType.UInt64 => ulong.Parse(text, culture),
                _ => decimal.Parse(text, NumberStyles.Float, culture),
            };
            return true;
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException)
        {
            return false;
        }
    }

    #endregion
}


