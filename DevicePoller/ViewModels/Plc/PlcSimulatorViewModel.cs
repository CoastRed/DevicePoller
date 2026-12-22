using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using DevicePoller.Core.Serial;
using DevicePoller.Localization;
using DevicePoller.Services;
using System.Collections.ObjectModel;
using System.IO.Ports;
using System.Net.Sockets;
using DevicePoller.Core.Modbus.Simulator;
using DevicePoller.Models;
using DevicePoller.ViewModels.Base;

namespace DevicePoller.ViewModels.Plc;

/// <summary>寄存器/线圈数据行：持久化点位的类型化视图（按字序+类型解码显示、可编辑）</summary>
public sealed partial class SimulatorRegisterRow : ViewModelBase
{
    private readonly VirtualPlcViewModel _owner;
    private bool _suppressChanged;

    /// <summary>从站号</summary>
    public byte SlaveId { get; }

    /// <summary>区类型（四个读功能码之一）</summary>
    public ModbusFunctionCode FunctionCode { get; }

    /// <summary>数据类型（决定解码方式与占用寄存器数）</summary>
    public RegisterDataType DataType { get; }

    /// <summary>类型简称（bool/short/ushort/int/uint/long/ulong/float/double）</summary>
    public string TypeDisplay => RegisterDataTypeInfo.ShortName(DataType);

    /// <summary>元素首地址（0 基）</summary>
    public ushort Address { get; }

    /// <summary>点位名称（未命名为空；编辑提交后同步配置）</summary>
    [ObservableProperty]
    public partial string PointName { get; set; }

    /// <summary>是否为位区（线圈/离散输入，布尔编辑）</summary>
    public bool IsBit => FunctionCode is ModbusFunctionCode.ReadCoils or ModbusFunctionCode.ReadDiscreteInputs;

    /// <summary>布尔值（位区行使用）</summary>
    [ObservableProperty]
    public partial bool BoolValue { get; set; }

    /// <summary>解码值文本（寄存器行使用，按类型格式）</summary>
    [ObservableProperty]
    public partial string ValueText { get; set; }

    /// <summary>打开本点位脚本配置（由所属虚拟 PLC 注入打开逻辑）</summary>
    public RelayCommand OpenScriptCommand { get; }

    /// <summary>删除本数据点位命令（由所属虚拟 PLC 注入删除逻辑）</summary>
    public RelayCommand RemoveCommand { get; }

    public SimulatorRegisterRow(
        VirtualPlcViewModel owner,
        byte slaveId,
        ModbusFunctionCode functionCode,
        RegisterDataType dataType,
        ushort address,
        string pointName,
        bool boolValue,
        string valueText,
        Action remove,
        Action openScript)
    {
        _owner = owner;
        OpenScriptCommand = new RelayCommand(openScript);
        RemoveCommand = new RelayCommand(remove);
        SlaveId = slaveId;
        FunctionCode = functionCode;
        DataType = dataType;
        Address = address;
        _suppressChanged = true;
        PointName = pointName;
        BoolValue = boolValue;
        ValueText = valueText;
        _suppressChanged = false;
    }

    partial void OnBoolValueChanged(bool value)
    {
        if (!_suppressChanged)
        {
            _owner.ApplyBitValue(this, value);
        }
    }

    partial void OnPointNameChanged(string value)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        if (!string.Equals(value, trimmed, StringComparison.Ordinal))
        {
            _suppressChanged = true;
            PointName = trimmed;
            _suppressChanged = false;
        }

        if (!_suppressChanged)
        {
            _owner.ApplyPointName(this, PointName);
        }
    }

    partial void OnValueTextChanged(string value)
    {
        if (!_suppressChanged)
        {
            _owner.ApplyTypedValue(this, value);
        }
    }

    /// <summary>外部（主站写入/重建）更新显示，不触发写回</summary>
    public void SetValues(bool boolValue, string valueText)
    {
        _suppressChanged = true;
        BoolValue = boolValue;
        ValueText = valueText;
        _suppressChanged = false;
    }
}

/// <summary>一键写入点位选项：汇总页面内已配置的类型化数据行供脚本选择</summary>
public sealed class SimulatorWritePointViewModel : ViewModelBase
{
    public SimulatorWritePointViewModel(VirtualPlcViewModel plc, SimulatorRegisterRow row)
    {
        Plc = plc;
        Row = row;
    }

    /// <summary>目标虚拟 PLC</summary>
    public VirtualPlcViewModel Plc { get; }

    /// <summary>目标类型化数据行</summary>
    public SimulatorRegisterRow Row { get; }

    /// <summary>点位名称；未命名时显示“未命名”</summary>
    public string PointName => string.IsNullOrWhiteSpace(Row.PointName)
        ? LangStrings.Get("Sim_PointUnnamed")
        : Row.PointName;

    /// <summary>语言热切换后刷新下拉显示文本</summary>
    internal void RefreshLocalization()
    {
        OnPropertyChanged(nameof(PointName));
        OnPropertyChanged(nameof(Display));
    }

    /// <summary>下拉显示文本；点位名称放最前，便于按名称查找</summary>
    public string Display => string.Join(" / ",
    [
        PointName,
        Plc.Name,
        LangStrings.Format("Sim_SlaveUnit", Row.SlaveId),
        LangStrings.Get("FC_" + Row.FunctionCode),
        Row.Address.ToString(),
        Row.TypeDisplay,
    ]);
}

#region 点位脚本编辑器

/// <summary>点位脚本弹框编辑器：长期随机脚本与触发式同步流程的临时草稿</summary>
public sealed partial class PointScriptEditorViewModel : ViewModelBase
{
    #region 字段与构造

    private readonly PlcSimulatorViewModel _page;
    private readonly VirtualPlcViewModel _plc;
    private readonly SimulatorRegisterRow _row;
    private readonly SimulatedPointConfig _pointConfig;

    public PointScriptEditorViewModel(
        PlcSimulatorViewModel page,
        VirtualPlcViewModel plc,
        SimulatorRegisterRow row,
        SimulatedPointConfig pointConfig,
        Action close)
    {
        _page = page;
        _plc = plc;
        _row = row;
        _pointConfig = pointConfig;
        Close = close;
        foreach (var candidate in plc.Rows)
        {
            TargetOptions.Add(new SimulatorWritePointViewModel(plc, candidate));
        }

        Load(pointConfig.Script ?? new SimulatedPointScriptConfig());
    }

    private Action Close { get; }

    #endregion

    #region 编辑器属性

    /// <summary>目标点位选项（仅同一虚拟 PLC）</summary>
    public ObservableCollection<SimulatorWritePointViewModel> TargetOptions { get; } = [];

    /// <summary>触发式同步流程草稿集合</summary>
    public ObservableCollection<PointScriptTriggerEditorViewModel> TriggerScripts { get; } = [];

    /// <summary>是否有触发流程</summary>
    public bool HasTriggerScripts => TriggerScripts.Count > 0;

    /// <summary>源点位显示名</summary>
    public string SourceDisplay => string.IsNullOrWhiteSpace(_row.PointName)
        ? LangStrings.Get("Sim_PointUnnamed")
        : _row.PointName;

    /// <summary>源点位完整标识（名称 / PLC / 从站 / 区 / 地址 / 类型）</summary>
    public string SourceDetail => string.Join(" / ",
    [
        SourceDisplay,
        _plc.Name,
        LangStrings.Format("Sim_SlaveUnit", _row.SlaveId),
        LangStrings.Get("FC_" + _row.FunctionCode),
        _row.Address.ToString(),
        _row.TypeDisplay,
    ]);

    /// <summary>语言热切换后刷新草稿展示与下拉选项</summary>
    internal void RefreshLocalization()
    {
        OnPropertyChanged(nameof(SourceDisplay));
        OnPropertyChanged(nameof(SourceDetail));
        OnPropertyChanged(nameof(RandomModeOptions));
        foreach (var option in TargetOptions)
        {
            option.RefreshLocalization();
        }

        foreach (var trigger in TriggerScripts)
        {
            trigger.RefreshLocalization();
        }
    }

    /// <summary>源点位是否为 Bool 类型</summary>
    public bool IsBoolSource => _row.IsBit;

    /// <summary>是否显示数值随机区间</summary>
    public bool ShowNumericRandom => !IsBoolSource;

    /// <summary>是否显示 Bool 随机概率</summary>
    public bool ShowBoolProbability => IsBoolSource;

    /// <summary>随机变化开关</summary>
    [ObservableProperty]
    public partial bool RandomEnabled { get; set; }

    /// <summary>随机模式选项（随语言热切换重建）</summary>
    public IReadOnlyList<string> RandomModeOptions =>
    [
        LangStrings.Get("Sim_RandomRange"),
        LangStrings.Get("Sim_RandomValues"),
    ];

    /// <summary>随机模式下拉索引（0 范围形，1 给定值）</summary>
    [ObservableProperty]
    public partial int RandomModeIndex { get; set; }

    /// <summary>是否为范围形随机</summary>
    public bool IsRangeRandom => RandomModeIndex == 0;

    /// <summary>是否为给定值随机</summary>
    public bool IsValuesRandom => RandomModeIndex == 1;

    /// <summary>随机变化间隔文本（毫秒）</summary>
    [ObservableProperty]
    public partial string RandomIntervalText { get; set; } = "1000";

    /// <summary>给定值随机信息文本</summary>
    [ObservableProperty]
    public partial string RandomGivenValuesText { get; set; } = "0";

    /// <summary>数值随机最小值文本</summary>
    [ObservableProperty]
    public partial string RandomMinText { get; set; } = "0";

    /// <summary>数值随机最大值文本</summary>
    [ObservableProperty]
    public partial string RandomMaxText { get; set; } = "100";

    /// <summary>Bool True 概率文本</summary>
    [ObservableProperty]
    public partial string RandomTrueProbabilityText { get; set; } = "50";

    /// <summary>保存/取消操作的状态提示</summary>
    [ObservableProperty]
    public partial string? StatusText { get; set; }

    partial void OnRandomEnabledChanged(bool value)
        => OnPropertyChanged(nameof(ShowNumericRandom));

    partial void OnRandomModeIndexChanged(int value)
    {
        OnPropertyChanged(nameof(IsRangeRandom));
        OnPropertyChanged(nameof(IsValuesRandom));
    }

    #endregion

    #region 命令与草稿转换

    /// <summary>新增触发式同步流程</summary>
    [RelayCommand]
    private void AddTrigger()
    {
        PointScriptTriggerEditorViewModel? trigger = null;
        trigger = new PointScriptTriggerEditorViewModel(
            TargetOptions,
            _row.DataType,
            () =>
            {
                var index = TriggerScripts.IndexOf(trigger!);
                if (index >= 0)
                {
                    TriggerScripts.RemoveAt(index);
                    OnPropertyChanged(nameof(HasTriggerScripts));
                }
            })
        {
            ConditionValueText = IsBoolSource ? "1" : "0",
        };
        TriggerScripts.Add(trigger);
        OnPropertyChanged(nameof(HasTriggerScripts));
    }

    /// <summary>校验并保存草稿；成功后关闭弹框</summary>
    [RelayCommand]
    private void Save()
    {
        StatusText = null;
        var script = BuildScript(out var error);
        if (!string.IsNullOrEmpty(error))
        {
            StatusText = error;
            return;
        }

        _page.ApplyPointScript(_plc, _pointConfig, script);
        Close();
    }

    /// <summary>取消编辑并关闭弹框</summary>
    [RelayCommand]
    private void Cancel() => Close();

    private SimulatedPointScriptConfig? BuildScript(out string error)
    {
        error = string.Empty;
        var hasRandom = false;
        var result = new SimulatedPointScriptConfig();

        if (RandomEnabled)
        {
            if (!TryParseInt(RandomIntervalText, 100, 3600000, out var interval))
            {
                error = LangStrings.Get("Sim_PointScriptRandomInvalid");
                return null;
            }

            var random = new SimulatorRandomChangeConfig
            {
                Enabled = true,
                Mode = RandomModeIndex == 1
                    ? SimulatorRandomChangeMode.Values
                    : SimulatorRandomChangeMode.Range,
                IntervalMilliseconds = interval,
                GivenValuesText = RandomGivenValuesText.Trim(),
            };
            if (RandomModeIndex == 1)
            {
                if (!TryParseTypedValues(RandomGivenValuesText, _row.DataType, out var givenValues) || givenValues.Count == 0)
                {
                    error = LangStrings.Get("Sim_PointScriptRandomInvalid");
                    return null;
                }
            }
            else if (IsBoolSource)
            {
                if (!TryParseInt(RandomTrueProbabilityText, 0, 100, out var probability))
                {
                    error = LangStrings.Get("Sim_PointScriptRandomInvalid");
                    return null;
                }

                random.TrueProbabilityPercent = probability;
            }
            else
            {
                if (!TryParseTyped(RandomMinText, _row.DataType, out var min)
                    || !TryParseTyped(RandomMaxText, _row.DataType, out var max)
                    || min > max)
                {
                    error = LangStrings.Get("Sim_PointScriptRandomInvalid");
                    return null;
                }

                random.MinValueText = RandomMinText.Trim();
                random.MaxValueText = RandomMaxText.Trim();
            }

            result.RandomChange = random;
            hasRandom = true;
        }

        var namedTriggers = TriggerScripts
            .Select(trigger => trigger.NameText.Trim())
            .Where(name => name.Length > 0)
            .ToList();
        var duplicateName = namedTriggers
            .GroupBy(name => name, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicateName is not null)
        {
            error = LangStrings.Get("Sim_PointScriptNameDuplicate");
            return null;
        }

        foreach (var draft in TriggerScripts)
        {
            var savedTrigger = draft.Build(_row.DataType, out var triggerError);
            if (!string.IsNullOrEmpty(triggerError))
            {
                error = triggerError;
                return null;
            }

            result.TriggerScripts.Add(savedTrigger);
        }

        var usedNames = result.TriggerScripts
            .Select(trigger => trigger.Name)
            .Where(name => name.Length > 0)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var unnamedIndex = 1;
        foreach (var trigger in result.TriggerScripts.Where(trigger => trigger.Name.Length == 0))
        {
            string generatedName;
            do
            {
                generatedName = $"{LangStrings.Get("Sim_PointUnnamed")}{unnamedIndex}";
                unnamedIndex++;
            }
            while (!usedNames.Add(generatedName));

            trigger.Name = generatedName;
        }

        return hasRandom || result.TriggerScripts.Count > 0 ? result : null;
    }

    private void Load(SimulatedPointScriptConfig script)
    {
        var random = script.RandomChange;
        RandomEnabled = random?.Enabled == true;
        RandomModeIndex = random?.Mode == SimulatorRandomChangeMode.Values ? 1 : 0;
        RandomGivenValuesText = random?.GivenValuesText ?? "0";
        RandomIntervalText = random?.IntervalMilliseconds.ToString() ?? "1000";
        RandomMinText = random?.MinValueText ?? "0";
        RandomMaxText = random?.MaxValueText ?? "100";
        RandomTrueProbabilityText = random?.TrueProbabilityPercent.ToString() ?? "50";
        foreach (var triggerConfig in script.TriggerScripts)
        {
            PointScriptTriggerEditorViewModel? trigger = null;
            trigger = new PointScriptTriggerEditorViewModel(
                TargetOptions,
                _row.DataType,
                () =>
                {
                    var index = TriggerScripts.IndexOf(trigger!);
                    if (index >= 0)
                    {
                        TriggerScripts.RemoveAt(index);
                        OnPropertyChanged(nameof(HasTriggerScripts));
                    }
                },
                triggerConfig);
            TriggerScripts.Add(trigger);
        }

        OnPropertyChanged(nameof(HasTriggerScripts));
    }

    private static bool TryParseInt(string? text, int min, int max, out int value)
        => int.TryParse(text?.Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out value)
           && value >= min
           && value <= max;

    private static bool TryParseTypedValues(string? text, RegisterDataType type, out List<decimal> values)
    {
        values = [];
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        foreach (var item in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!TryParseTyped(item, type, out var value))
            {
                values = [];
                return false;
            }

            values.Add(value);
        }

        return values.Count > 0;
    }

    private static bool TryParseTyped(string? text, RegisterDataType type, out decimal value)
    {
        value = 0m;
        if (string.IsNullOrWhiteSpace(text) || SimulatorTypedValue.Encode(text, RegisterWordOrder.ABCD, type) is null)
        {
            return false;
        }

        try
        {
            value = type switch
            {
                RegisterDataType.Int16 => short.Parse(text.Trim(), System.Globalization.CultureInfo.InvariantCulture),
                RegisterDataType.UInt16 => ushort.Parse(text.Trim(), System.Globalization.CultureInfo.InvariantCulture),
                RegisterDataType.Int32 => int.Parse(text.Trim(), System.Globalization.CultureInfo.InvariantCulture),
                RegisterDataType.UInt32 => uint.Parse(text.Trim(), System.Globalization.CultureInfo.InvariantCulture),
                RegisterDataType.Int64 => long.Parse(text.Trim(), System.Globalization.CultureInfo.InvariantCulture),
                RegisterDataType.UInt64 => ulong.Parse(text.Trim(), System.Globalization.CultureInfo.InvariantCulture),
                _ => decimal.Parse(text.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture),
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

/// <summary>触发式同步流程草稿：条件与顺序步骤列表</summary>
public sealed partial class PointScriptTriggerEditorViewModel : ViewModelBase
{
    #region 字段与构造

    private readonly RegisterDataType _sourceType;
    private readonly ObservableCollection<SimulatorWritePointViewModel> _targetOptions;

    public PointScriptTriggerEditorViewModel(
        ObservableCollection<SimulatorWritePointViewModel> targetOptions,
        RegisterDataType sourceType,
        Action remove,
        SimulatedPointTriggerScriptConfig? config = null)
    {
        _targetOptions = targetOptions;
        _sourceType = sourceType;
        RemoveCommand = new RelayCommand(() => remove());
        if (config is null)
        {
            AddWriteStep();
        }
        else
        {
            Load(config);
        }
    }

    /// <summary>删除当前触发流程</summary>
    public RelayCommand RemoveCommand { get; }

    #endregion

    #region 流程属性

    /// <summary>目标点位选项（仅同一虚拟 PLC）</summary>
    public ObservableCollection<SimulatorWritePointViewModel> TargetOptions => _targetOptions;

    /// <summary>顺序步骤草稿集合</summary>
    public ObservableCollection<PointScriptStepEditorViewModel> Steps { get; } = [];

    /// <summary>是否有步骤</summary>
    public bool HasSteps => Steps.Count > 0;

    /// <summary>流程名称输入</summary>
    [ObservableProperty]
    public partial string NameText { get; set; } = string.Empty;

    /// <summary>是否启用流程</summary>
    [ObservableProperty]
    public partial bool IsEnabled { get; set; } = true;

    /// <summary>比较符下拉选项</summary>
    public IReadOnlyList<string> OperatorOptions { get; } =
    [
        LangStrings.Get("Sim_ConditionEqual"),
        LangStrings.Get("Sim_ConditionNotEqual"),
        LangStrings.Get("Sim_ConditionGreaterThan"),
        LangStrings.Get("Sim_ConditionGreaterThanOrEqual"),
        LangStrings.Get("Sim_ConditionLessThan"),
        LangStrings.Get("Sim_ConditionLessThanOrEqual"),
    ];

    /// <summary>比较符下拉索引</summary>
    [ObservableProperty]
    public partial int ConditionOperatorIndex { get; set; }

    /// <summary>语言热切换后刷新触发流程下拉选项</summary>
    internal void RefreshLocalization()
    {
        OnPropertyChanged(nameof(OperatorOptions));
        foreach (var step in Steps)
        {
            step.RefreshLocalization();
        }
    }

    /// <summary>条件值文本</summary>
    [ObservableProperty]
    public partial string ConditionValueText { get; set; } = "0";

    #endregion

    #region 步骤命令与草稿转换

    /// <summary>添加写入步骤</summary>
    [RelayCommand]
    private void AddWriteStep()
    {
        var step = CreateStep();
        step.StepTypeIndex = 0;
        Steps.Add(step);
        OnPropertyChanged(nameof(HasSteps));
    }

    /// <summary>添加延迟步骤</summary>
    [RelayCommand]
    private void AddDelayStep()
    {
        var step = CreateStep();
        step.StepTypeIndex = 1;
        step.DelayText = "1000";
        Steps.Add(step);
        OnPropertyChanged(nameof(HasSteps));
    }

    /// <summary>移动顺序步骤</summary>
    internal void MoveStep(PointScriptStepEditorViewModel step, int offset)
    {
        var index = Steps.IndexOf(step);
        var target = index + offset;
        if (index < 0 || target < 0 || target >= Steps.Count)
        {
            return;
        }

        Steps.Move(index, target);
    }

    /// <summary>转换为持久化触发流程</summary>
    internal SimulatedPointTriggerScriptConfig Build(RegisterDataType sourceType, out string error)
    {
        error = string.Empty;
        if (!TryParseCondition(sourceType, out var conditionValue))
        {
            error = LangStrings.Get("Sim_PointScriptConditionInvalid");
            return new();
        }

        var result = new SimulatedPointTriggerScriptConfig
        {
            Name = NameText.Trim(),
            Enabled = IsEnabled,
            Operator = (SimulatorComparisonOperator)ConditionOperatorIndex,
            ValueText = ConditionValueText.Trim(),
        };
        foreach (var step in Steps)
        {
            var savedStep = step.Build(sourceType, out var stepError);
            if (!string.IsNullOrEmpty(stepError))
            {
                error = stepError;
                return new();
            }

            result.Steps.Add(savedStep);
        }

        if (result.Steps.Count == 0 || result.Steps.All(step => step.StepType != SimulatorPointStepType.Write))
        {
            error = LangStrings.Get("Sim_PointScriptNoWrite");
        }

        return result;
    }

    private PointScriptStepEditorViewModel CreateStep()
    {
        PointScriptStepEditorViewModel? step = null;
        step = new PointScriptStepEditorViewModel(
            _targetOptions,
            offset => MoveStep(step!, offset),
            () =>
            {
                var index = Steps.IndexOf(step!);
                if (index >= 0)
                {
                    Steps.RemoveAt(index);
                    OnPropertyChanged(nameof(HasSteps));
                }
            })
        {
            SelectedTarget = _targetOptions.FirstOrDefault(),
        };
        return step;
    }

    private bool TryParseCondition(RegisterDataType sourceType, out decimal value)
    {
        value = 0m;
        var text = ConditionValueText.Trim();
        if (sourceType == RegisterDataType.Bool)
        {
            return text.ToLowerInvariant() is "0" or "1" or "true" or "false";
        }

        if (string.IsNullOrWhiteSpace(text) || SimulatorTypedValue.Encode(text, RegisterWordOrder.ABCD, sourceType) is null)
        {
            return false;
        }

        return decimal.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value);
    }

    private void Load(SimulatedPointTriggerScriptConfig config)
    {
        NameText = config.Name;
        IsEnabled = config.Enabled;
        ConditionOperatorIndex = (int)config.Operator;
        ConditionValueText = config.ValueText;
        foreach (var stepConfig in config.Steps)
        {
            PointScriptStepEditorViewModel? step = null;
            step = new PointScriptStepEditorViewModel(
                _targetOptions,
                offset => MoveStep(step!, offset),
                () =>
                {
                    var index = Steps.IndexOf(step!);
                    if (index >= 0)
                    {
                        Steps.RemoveAt(index);
                        OnPropertyChanged(nameof(HasSteps));
                    }
                },
                stepConfig);
            Steps.Add(step);
        }

        OnPropertyChanged(nameof(HasSteps));
    }

    #endregion
}

/// <summary>触发流程步骤草稿：写入点位或延迟毫秒</summary>
public sealed partial class PointScriptStepEditorViewModel : ViewModelBase
{
    #region 字段与构造

    private readonly ObservableCollection<SimulatorWritePointViewModel> _targetOptions;

    public PointScriptStepEditorViewModel(
        ObservableCollection<SimulatorWritePointViewModel> targetOptions,
        Action<int> move,
        Action remove,
        SimulatedPointStepConfig? config = null)
    {
        _targetOptions = targetOptions;
        MoveUpCommand = new RelayCommand(() => move(-1));
        MoveDownCommand = new RelayCommand(() => move(1));
        RemoveCommand = new RelayCommand(() => remove());
        if (config is null)
        {
            return;
        }

        StepTypeIndex = config.StepType == SimulatorPointStepType.Delay ? 1 : 0;
        ValueExpression = config.ValueExpression;
        DelayText = config.DelayMilliseconds.ToString();
        SelectedTarget = _targetOptions.FirstOrDefault(option =>
            option.Row.SlaveId == config.TargetUnitId
            && option.Row.FunctionCode == config.TargetFunctionCode
            && option.Row.DataType == config.TargetDataType
            && option.Row.Address == config.TargetAddress);
    }

    /// <summary>上移当前步骤</summary>
    public RelayCommand MoveUpCommand { get; }

    /// <summary>下移当前步骤</summary>
    public RelayCommand MoveDownCommand { get; }

    /// <summary>删除当前步骤</summary>
    public RelayCommand RemoveCommand { get; }

    #endregion

    #region 步骤属性

    /// <summary>目标点位选项（仅同一虚拟 PLC）</summary>
    public ObservableCollection<SimulatorWritePointViewModel> TargetOptions => _targetOptions;

    /// <summary>步骤类型下拉选项（随语言热切换重建）</summary>
    public IReadOnlyList<string> StepTypeOptions =>
    [
        LangStrings.Get("Sim_StepWrite"),
        LangStrings.Get("Sim_StepDelay"),
    ];

    /// <summary>步骤类型下拉索引（0 写入，1 延迟）</summary>
    [ObservableProperty]
    public partial int StepTypeIndex { get; set; }

    /// <summary>目标点位</summary>
    [ObservableProperty]
    public partial SimulatorWritePointViewModel? SelectedTarget { get; set; }

    /// <summary>语言热切换后刷新步骤类型下拉选项</summary>
    internal void RefreshLocalization()
        => OnPropertyChanged(nameof(StepTypeOptions));

    /// <summary>目标值表达式</summary>
    [ObservableProperty]
    public partial string ValueExpression { get; set; } = "0";

    /// <summary>延迟毫秒文本</summary>
    [ObservableProperty]
    public partial string DelayText { get; set; } = "1000";

    /// <summary>是否为写入步骤</summary>
    public bool IsWrite => StepTypeIndex == 0;

    /// <summary>是否为延迟步骤</summary>
    public bool IsDelay => StepTypeIndex == 1;

    /// <summary>目标是否为 Bool 点位</summary>
    public bool IsBoolTarget => SelectedTarget?.Row.IsBit == true;

    partial void OnStepTypeIndexChanged(int value)
    {
        OnPropertyChanged(nameof(IsWrite));
        OnPropertyChanged(nameof(IsDelay));
    }

    partial void OnSelectedTargetChanged(SimulatorWritePointViewModel? value)
        => OnPropertyChanged(nameof(IsBoolTarget));

    #endregion

    #region 草稿转换

    /// <summary>转换为持久化步骤配置</summary>
    internal SimulatedPointStepConfig Build(RegisterDataType sourceType, out string error)
    {
        error = string.Empty;
        if (StepTypeIndex == 1)
        {
            if (!int.TryParse(DelayText.Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var delay)
                || delay is < 1 or > 3600000)
            {
                error = LangStrings.Get("Sim_PointScriptDelayInvalid");
                return new();
            }

            return new SimulatedPointStepConfig
            {
                StepType = SimulatorPointStepType.Delay,
                DelayMilliseconds = delay,
            };
        }

        var target = SelectedTarget;
        if (target is null)
        {
            error = LangStrings.Get("Sim_PointScriptTargetRequired");
            return new();
        }

        var expression = ValueExpression.Trim();
        if (target.Row.IsBit)
        {
            if (expression.ToLowerInvariant() is not ("0" or "1" or "true" or "false"))
            {
                error = LangStrings.Get("Sim_PointScriptBoolActionInvalid");
                return new();
            }
        }
        else if (!SimulatorValueExpression.TryParse(expression, out _, out var parseError))
        {
            error = parseError;
            return new();
        }

        return new SimulatedPointStepConfig
        {
            StepType = SimulatorPointStepType.Write,
            TargetUnitId = target.Row.SlaveId,
            TargetFunctionCode = target.Row.FunctionCode,
            TargetDataType = target.Row.DataType,
            TargetAddress = target.Row.Address,
            ValueExpression = expression,
        };
    }

    #endregion
}

#endregion
/// <summary>一键写入脚本：可跨虚拟 PLC 按步骤顺序写入多个点位</summary>
public sealed partial class SimulatorWriteScriptViewModel : WriteScriptViewModelBase
{
    #region 字段与构造

    private readonly PlcSimulatorViewModel _page;

    internal SimulatorWriteScriptViewModel(PlcSimulatorViewModel page, SimulatorWriteScriptConfig config)
    {
        _page = page;
        Config = config;
        Name = config.Name;
        foreach (var step in config.Steps)
        {
            AddStep(new SimulatorWriteStepViewModel(this, step));
        }
    }

    internal SimulatorWriteScriptConfig Config { get; }

    /// <summary>脚本名称</summary>
    [ObservableProperty]
    public partial string Name { get; set; }

    protected override string StepCountKey => "Sim_ScriptStepCount";
    partial void OnNameChanged(string value) => OnNameChangedCore(value);

    #endregion

    #region 基类钩子与步骤管理

    /// <summary>执行脚本（页面实现写入引擎）</summary>
    protected override Task ExecuteCore()
    {
        _page.ExecuteWriteScript(this);
        return Task.CompletedTask;
    }

    /// <summary>名称变更写回工程配置</summary>
    protected override void OnNameChangedCore(string value) => Config.Name = value;

    /// <summary>步骤在配置列表中的位置重排</summary>
    protected override void MoveStepCore(int index, int target)
    {
        var config = Config.Steps[index];
        Config.Steps.RemoveAt(index);
        Config.Steps.Insert(target, config);
    }

    /// <summary>从工程配置移除步骤</summary>
    protected override void RemoveStepCore(WriteStepViewModelBase step)
        => Config.Steps.Remove(((SimulatorWriteStepViewModel)step).Config);

    /// <summary>添加步骤：先写入配置再交由基类刷新序号</summary>
    internal void AddStep(SimulatorWriteStepConfig config)
    {
        Config.Steps.Add(config);
        AddStep(new SimulatorWriteStepViewModel(this, config));
    }

    internal SimulatorWritePointViewModel? FindPoint(SimulatorWriteStepConfig config)
        => _page.FindWritePoint(config);

    #endregion
}

/// <summary>一键写入步骤：展示并编辑一个点位的写入值</summary>
public sealed partial class SimulatorWriteStepViewModel : WriteStepViewModelBase
{
    #region 字段与构造

    private readonly SimulatorWriteScriptViewModel _owner;

    internal SimulatorWriteStepViewModel(SimulatorWriteScriptViewModel owner, SimulatorWriteStepConfig config) : base(owner)
    {
        _owner = owner;
        Config = config;
        ValueText = config.ValueText;
    }

    internal SimulatorWriteStepConfig Config { get; }

    /// <summary>写入值文本；线圈点位支持 0/1/True/False</summary>
    [ObservableProperty]
    public partial string ValueText { get; set; }

    partial void OnValueTextChanged(string value) => OnValueChangedCore(value);

    /// <summary>目标虚拟 PLC 名称</summary>
    public string ServerName => Config.ServerName;

    /// <summary>目标从站号</summary>
    public byte SlaveId => Config.SlaveId;

    /// <summary>目标区类型显示名</summary>
    public string AreaDisplay => LangStrings.Get("FC_" + Config.FunctionCode);

    /// <summary>目标地址</summary>
    public ushort Address => Config.Address;

    /// <summary>目标数据类型简称</summary>
    public string TypeDisplay => RegisterDataTypeInfo.ShortName(Config.DataType);

    protected override string MissingPointText => LangStrings.Get("Sim_PointMissing");

    /// <summary>值文本变更写回工程配置</summary>
    protected override void OnValueChangedCore(string value) => Config.ValueText = value;

    /// <summary>解析步骤引用的点位名称</summary>
    protected override string? ResolvePointName() => _owner.FindPoint(Config)?.PointName;

    #endregion
}
/// 虚拟 PLC 卡片：一个 Modbus TCP/RTU 从站服务实例（多实例并行）
/// 原始存储按“从站 × 四区”稀疏持久化；数据点位是存储之上的类型化视图；
/// 字序为 PLC 级，决定全部点位解码/编码时的字序；数据变更双向同步并触发工程保存
/// </summary>
public sealed partial class VirtualPlcViewModel : LocalizationAwareViewModelBase, IDisposable
{
    #region 字段与构造

    /// <summary>区类型下拉顺序（与监控页四区一致）</summary>
    public static IReadOnlyList<ModbusFunctionCode> AreaOptions { get; } =
    [
        ModbusFunctionCode.ReadCoils,
        ModbusFunctionCode.ReadDiscreteInputs,
        ModbusFunctionCode.ReadHoldingRegisters,
        ModbusFunctionCode.ReadInputRegisters,
    ];

    private readonly PlcSimulatorViewModel _page;
    private readonly SimulatedServerConfig _config;
    private readonly SimulatedPlcServer _server;
    private readonly Dictionary<(byte Unit, ModbusFunctionCode Area, RegisterDataType Type, int Address), SimulatorRegisterRow> _rowIndex = [];
    private readonly SimulatorPointScriptRuntimeBridge _scriptRuntime;
    private readonly Dictionary<SimulatorPointKey, decimal> _pointValues = [];
    private readonly object _scriptSaveSync = new();
    private SimulatorPointScriptEngine? _scriptEngine;
    private System.Threading.Timer? _scriptTimer;
    private System.Threading.Timer? _runtimeSaveTimer;
    private bool _runtimeSaveDirty;
    private long _lastRuntimeSaveAt;

    public VirtualPlcViewModel(PlcSimulatorViewModel page, SimulatedServerConfig config)
    {
        _page = page;
        _config = config;
        _server = new SimulatedPlcServer();
        _server.DataChanged += OnDataChanged;

        foreach (var unitId in config.Slaves.Select(s => s.UnitId)
                     .Concat(config.Points.Select(p => p.UnitId))
                     .Distinct())
        {
            EnsureStorage(unitId);
        }

        _scriptRuntime = new SimulatorPointScriptRuntimeBridge(this);
        RebuildRows();
        RefreshPointValueCache();
        StatusText = LangStrings.Get("Sim_Stopped");
    }

    #endregion

    #region 卡片头状态与启停

    /// <summary>虚拟 PLC 名称（创建后不可改）</summary>
    public string Name => _config.Name;

    /// <summary>所属页面（移动端寄存器页经它锁定目标 PLC 并进入添加点位表单）</summary>
    public PlcSimulatorViewModel Page => _page;

    /// <summary>标签列表</summary>
    public IReadOnlyList<string> Tags => _config.Tags;

    /// <summary>PLC 级数据顺序（供页面脚本按目标 PLC 编码）</summary>
    public RegisterWordOrder WordOrder => _config.WordOrder;

    /// <summary>字序说明（如 ABCD，卡片头展示）</summary>
    public string WordOrderDisplay => _config.WordOrder.ToString();

    /// <summary>是否为 TCP 协议</summary>
    public bool IsTcp => _config.Protocol == ModbusTransport.Tcp;

    /// <summary>是否运行中</summary>
    [ObservableProperty]
    public partial bool IsRunning { get; set; }

    /// <summary>卡片状态（驱动状态点颜色）</summary>
    [ObservableProperty]
    public partial VirtualPlcStatus StatusKind { get; set; } = VirtualPlcStatus.Stopped;

    /// <summary>脚本当前时间（应用默认取本机时间；测试可固定时间保证延迟确定性）</summary>
    public DateTimeOffset ScriptNow { get; set; } = DateTimeOffset.Now;

    /// <summary>状态文本</summary>
    [ObservableProperty]
    public partial string StatusText { get; set; }

    /// <summary>点位脚本运行状态或错误提示</summary>
    [ObservableProperty]
    public partial string? ScriptStatusText { get; set; }

    /// <summary>是否展开数据表格（收起后仅显示分组头）</summary>
    [ObservableProperty]
    public partial bool IsExpanded { get; set; } = true;

    /// <summary>切换展开/收起</summary>
    [RelayCommand]
    private void ToggleExpanded()
        => IsExpanded = !IsExpanded;

    /// <summary>语言热切换后刷新可还原的卡片状态文案</summary>
    internal void RefreshLocalization()
    {
        StatusText = StatusKind switch
        {
            VirtualPlcStatus.Running => _config.Protocol == ModbusTransport.Tcp
                ? LangStrings.Format("Sim_RunningTcp", _config.Host, _config.Port)
                : LangStrings.Format("Sim_RunningRtu", _config.PortName, _config.BaudRate),
            VirtualPlcStatus.Stopped => LangStrings.Get("Sim_Stopped"),
            _ => StatusText,
        };
    }

    protected override void OnCultureChangedCore() => RefreshLocalization();

    /// <summary>状态点颜色</summary>
    public Avalonia.Media.IBrush StatusBrush => StatusKind switch
    {
        VirtualPlcStatus.Running => Avalonia.Media.Brushes.Green,
        VirtualPlcStatus.Failed => Avalonia.Media.Brushes.OrangeRed,
        _ => Avalonia.Media.Brushes.Gray,
    };

    partial void OnStatusKindChanged(VirtualPlcStatus value)
        => OnPropertyChanged(nameof(StatusBrush));

    [RelayCommand]
    private Task StartAsync()
    {
        if (IsRunning)
        {
            return Task.CompletedTask;
        }

        try
        {
            if (_config.MaxResponsiveUnitId is < 1 or > 247)
            {
                StatusKind = VirtualPlcStatus.Failed;
                StatusText = LangStrings.Get("Sim_MaxUnitInvalid");
                return Task.CompletedTask;
            }

            if (_config.Protocol == ModbusTransport.Tcp)
            {
                var port = _config.Port;
                if (port is < 1 or > 65535)
                {
                    StatusKind = VirtualPlcStatus.Failed;
                    StatusText = LangStrings.Get("Sim_PortInvalid");
                    return Task.CompletedTask;
                }

                _server.StartTcp(port, _config.Host);
                IsRunning = true;
                StatusKind = VirtualPlcStatus.Running;
                StatusText = LangStrings.Format("Sim_RunningTcp", _config.Host, port);
            }
            else
            {
                _server.StartRtu(_config.PortName, _config.BaudRate, _config.Parity, _config.StopBits);
                IsRunning = true;
                StatusKind = VirtualPlcStatus.Running;
                StatusText = LangStrings.Format("Sim_RunningRtu", _config.PortName, _config.BaudRate);
            }

            ApplyPersistedValues();
            StartPointScripts();
        }
        catch (Exception ex)
        {
            Serilog.Log.ForContext<VirtualPlcViewModel>().Error(ex, "模拟器启动失败 PLC={Plc} TCP端口={Port} 串口={SerialPort}", Name, _config.Port, _config.PortName);
            StatusKind = VirtualPlcStatus.Failed;
            StatusText = ResolveStartFailureText(ex, _config);
        }

        _page.RefreshAggregates();
        return Task.CompletedTask;
    }

    /// <summary>启动失败文案：TCP 绑定 1024 以下端口被系统拒绝时给出改端口提示，其余沿用异常原文</summary>
    public static string ResolveStartFailureText(Exception ex, SimulatedServerConfig config)
        => config.Protocol == ModbusTransport.Tcp && config.Port is > 0 and < 1024 && IsAccessDenied(ex)
            ? LangStrings.Format("Sim_StartPortDenied", config.Port)
            : LangStrings.Format("Sim_StartFailed", ex.Message);

    // 沿内部异常链查找套接字"拒绝访问"（Linux 上为 EACCES，即 Permission denied）
    private static bool IsAccessDenied(Exception ex)
    {
        for (var current = ex; current is not null; current = current.InnerException)
        {
            if (current is SocketException { SocketErrorCode: SocketError.AccessDenied })
            {
                return true;
            }
        }

        return false;
    }

    [RelayCommand]
    private Task StopAsync()
    {
        if (!IsRunning)
        {
            return Task.CompletedTask;
        }

        _server.Stop();
        IsRunning = false;
        StatusKind = VirtualPlcStatus.Stopped;
        StatusText = LangStrings.Get("Sim_Stopped");
        _page.RefreshAggregates();
        return Task.CompletedTask;
    }

    #endregion

    #region 从站管理

    /// <summary>是否存在从站</summary>
    public bool HasSlaves => _config.Slaves.Count > 0;

    /// <summary>从站号输入（按编号删除从站）</summary>
    [ObservableProperty]
    public partial string NewSlaveIdText { get; set; } = "1";

    /// <summary>从站操作状态提示</summary>
    [ObservableProperty]
    public partial string? SlaveStatusText { get; set; }

    /// <summary>按输入删除从站（确认后级联删除其点位定义；原始存储随从站一并删除）</summary>
    [RelayCommand]
    private async Task RemoveSlaveAsync()
    {
        if (!byte.TryParse(NewSlaveIdText.Trim(), out var unitId)
            || !_config.Slaves.Any(s => s.UnitId == unitId))
        {
            SlaveStatusText = LangStrings.Get("Sim_NoSlave");
            return;
        }

        var confirmed = await _page.ConfirmAsync(
            LangStrings.Get("Sim_DeleteSlaveTitle"),
            LangStrings.Format("Sim_DeleteSlaveMessage", unitId));
        if (!confirmed)
        {
            return;
        }

        var slaveConfig = _config.Slaves.FirstOrDefault(s => s.UnitId == unitId);
        if (slaveConfig is not null)
        {
            _config.Slaves.Remove(slaveConfig);
            _config.Points.RemoveAll(p => p.UnitId == unitId);
        }

        _server.RemoveUnit(unitId);
        OnPropertyChanged(nameof(HasSlaves));
        RebuildRows();
        _page.RefreshWritePointOptions();
        SlaveStatusText = null;
        _page.RaiseProjectChanged();
        _page.RefreshAggregates();
    }

    /// <summary>删除整个虚拟 PLC（转发页面统一确认与级联删除）</summary>
    [RelayCommand]
    private Task RemoveSelfAsync() => _page.RemovePlcInternal(this);

    #endregion

    #region 数据点位管理

    /// <summary>寄存器/线圈数据行（全部从站汇总展示，每个持久化点位一行）</summary>
    public ObservableCollection<SimulatorRegisterRow> Rows { get; } = [];

    /// <summary>按类型化点位键查找数据行；同地址多类型时使用数据类型消歧</summary>
    public SimulatorRegisterRow? FindRegisterRow(byte unitId, ModbusFunctionCode area, RegisterDataType dataType, ushort address)
        => _rowIndex.TryGetValue((unitId, area, dataType, address), out var row) ? row : null;

    /// <summary>应用点位名称修改；按点位完整键定位，避免同地址多类型互相覆盖</summary>
    internal void ApplyPointName(SimulatorRegisterRow row, string name)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        var point = _config.Points.FirstOrDefault(p =>
            p.UnitId == row.SlaveId
            && p.FunctionCode == row.FunctionCode
            && p.DataType == row.DataType
            && p.Address == row.Address);
        if (point is null || string.Equals(point.Name, trimmed, StringComparison.Ordinal))
        {
            return;
        }

        point.Name = trimmed;
        _page.RefreshWritePointOptions();
        _page.RaiseProjectChanged();
    }

    /// <summary>获取从站原始值存储；不存在时创建并注册到运行服务</summary>
    private SimulatedSlaveStorageConfig EnsureStorage(byte unitId)
    {
        var slave = FindSlave(unitId);
        if (slave is not null)
        {
            return slave;
        }

        slave = new SimulatedSlaveStorageConfig { UnitId = unitId };
        _config.Slaves.Add(slave);
        _server.EnsureUnit(unitId);
        OnPropertyChanged(nameof(HasSlaves));
        return slave;
    }

    /// <summary>
    /// 向虚拟 PLC 批量添加持久化点位；任一重复或越界时整批拒绝。
    /// 同地址不同数据类型允许并存，共享从站原始值
    /// </summary>
    public string? TryAddPoints(byte unitId, ModbusFunctionCode area, RegisterDataType dataType, ushort start, ushort count, string name)
    {
        var isBitArea = area is ModbusFunctionCode.ReadCoils or ModbusFunctionCode.ReadDiscreteInputs;
        if (count < 1
            || (isBitArea && dataType != RegisterDataType.Bool)
            || (!isBitArea && dataType == RegisterDataType.Bool))
        {
            return LangStrings.Get("Sim_PointInvalid");
        }

        var block = RegisterDataTypeInfo.RegisterCount(dataType);
        var span = (long)count * block;
        if (span - 1 > ushort.MaxValue - start)
        {
            return LangStrings.Get("Sim_PointInvalid");
        }

        var points = new List<SimulatedPointConfig>();
        for (var i = 0; i < count; i++)
        {
            points.Add(new SimulatedPointConfig
            {
                UnitId = unitId,
                Name = string.IsNullOrWhiteSpace(name)
                    ? string.Empty
                    : count == 1 ? name.Trim() : $"{name.Trim()}-{i + 1}",
                FunctionCode = area,
                Address = (ushort)(start + (long)i * block),
                DataType = dataType,
            });
        }

        if (points.Any(point => _config.Points.Any(existing =>
                existing.UnitId == point.UnitId
                && existing.FunctionCode == point.FunctionCode
                && existing.DataType == point.DataType
                && existing.Address == point.Address)))
        {
            return LangStrings.Get("Sim_PointExists");
        }

        EnsureStorage(unitId);
        _config.Points.AddRange(points);
        RebuildRows();
        _page.RefreshWritePointOptions();
        _page.RaiseProjectChanged();
        return null;
    }

    /// <summary>带确认删除点位（移动端寄存器行"更多"入口）：确认后转调行上既有删除命令；运行中不执行</summary>
    [RelayCommand(CanExecute = nameof(CanRequestRemovePoint))]
    private async Task RequestRemovePointAsync(SimulatorRegisterRow? row)
    {
        if (row is null || IsRunning)
        {
            return;
        }

        var display = string.IsNullOrWhiteSpace(row.PointName)
            ? $"{PollPointRow.GetAreaDisplay(row.FunctionCode)} {row.Address}"
            : row.PointName;
        if (!await _page.ConfirmAsync(
                LangStrings.Get("Mobile_DeletePointTitle"),
                LangStrings.Format("Mobile_DeletePointMessage", display)))
        {
            return;
        }

        row.RemoveCommand.Execute(null);
    }

    private bool CanRequestRemovePoint(SimulatorRegisterRow? row) => row is not null && !IsRunning;

    /// <summary>删除点位定义；从站原始值保留，供后续补建同定义点位时恢复</summary>
    private void RemovePoint(SimulatedPointConfig point)
    {
        if (!_config.Points.Remove(point))
        {
            return;
        }

        RebuildRows();
        RemovePointValueCache(point);
        RebuildScriptEngine();
        _page.RefreshWritePointOptions();
        _page.RaiseProjectChanged();
    }

    #endregion
    #region 数据行写回与外部同步

    private SimulatedSlaveStorageConfig? FindSlave(byte unitId)
        => _config.Slaves.FirstOrDefault(s => s.UnitId == unitId);

    /// <summary>位区行编辑写回（从站级稀疏存储 + 运行缓冲）</summary>
    internal void ApplyBitValue(SimulatorRegisterRow row, bool value)
    {
        var oldValue = TryGetPointValue(row, out var previous) ? previous : 0m;
        WriteBitValue(row, value);
        UpdatePointValueCache(row);
        NotifyScriptValueChanged(row, oldValue);
        _page.RaiseProjectChanged();
    }

    /// <summary>位区脚本写入：由页面在批量完成后统一保存工程</summary>
    internal void WriteBitValue(SimulatorRegisterRow row, bool value)
    {
        var slave = FindSlave(row.SlaveId);
        if (slave is null)
        {
            return;
        }

        if (row.FunctionCode == ModbusFunctionCode.ReadCoils)
        {
            slave.CoilValues[row.Address] = value;
        }
        else
        {
            slave.DiscreteInputValues[row.Address] = value;
        }

        if (IsRunning)
        {
            try
            {
                if (row.FunctionCode == ModbusFunctionCode.ReadCoils)
                {
                    _server.WriteCoil(row.SlaveId, row.Address, value);
                }
                else
                {
                    _server.WriteDiscreteInput(row.SlaveId, row.Address, value);
                }
            }
            catch (InvalidOperationException)
            {
                // 运行状态刚切换时的竞态，忽略写缓冲失败
            }
        }

        RefreshRow(row);
    }
    /// <summary>
    /// 寄存器行编辑写回：按“字序 + 类型”解析文本并拆成原始字，
    /// 写入从站级稀疏存储与运行缓冲；非法或溢出时行内回退
    /// </summary>
    internal void ApplyTypedValue(SimulatorRegisterRow row, string text)
    {
        var oldValue = TryGetPointValue(row, out var previous) ? previous : 0m;
        var words = SimulatorTypedValue.Encode(text, _config.WordOrder, row.DataType);
        if (words is null)
        {
            // 非法输入：回退为当前解码值
            row.SetValues(row.BoolValue, DecodeRowText(row));
            return;
        }

        WriteTypedValue(row, words);
        UpdatePointValueCache(row);
        NotifyScriptValueChanged(row, oldValue);
        _page.RaiseProjectChanged();
    }

    /// <summary>寄存器脚本写入：由页面在批量完成后统一保存工程</summary>
    internal void WriteTypedValue(SimulatorRegisterRow row, ushort[] words)
    {
        var slave = FindSlave(row.SlaveId);
        if (slave is null)
        {
            return;
        }

        if (row.FunctionCode == ModbusFunctionCode.ReadHoldingRegisters)
        {
            for (var i = 0; i < words.Length; i++)
            {
                slave.HoldingRegisterValues[(ushort)(row.Address + i)] = words[i];
            }
        }
        else
        {
            for (var i = 0; i < words.Length; i++)
            {
                slave.InputRegisterValues[(ushort)(row.Address + i)] = words[i];
            }
        }

        if (IsRunning)
        {
            try
            {
                for (var i = 0; i < words.Length; i++)
                {
                    if (row.FunctionCode == ModbusFunctionCode.ReadHoldingRegisters)
                    {
                        _server.WriteRegister(row.SlaveId, (ushort)(row.Address + i), words[i]);
                    }
                    else
                    {
                        _server.WriteInputRegister(row.SlaveId, (ushort)(row.Address + i), words[i]);
                    }
                }
            }
            catch (InvalidOperationException)
            {
                // 运行状态刚切换时的竞态，忽略写缓冲失败
            }
        }

        RefreshRowsForArea(row.SlaveId, row.FunctionCode);
    }
    /// <summary>读取行当前解码文本（运行中读缓冲，停止时读稀疏存储）</summary>
    private string DecodeRowText(SimulatorRegisterRow row)
    {
        var slave = FindSlave(row.SlaveId);
        if (slave is null)
        {
            return "0";
        }

        var block = RegisterDataTypeInfo.RegisterCount(row.DataType);
        var words = new ushort[block];
        for (var i = 0; i < block; i++)
        {
            var address = (ushort)(row.Address + i);
            words[i] = IsRunning
                ? row.FunctionCode == ModbusFunctionCode.ReadInputRegisters
                    ? _server.ReadInputRegister(row.SlaveId, address)
                    : _server.ReadRegister(row.SlaveId, address)
                : row.FunctionCode == ModbusFunctionCode.ReadInputRegisters
                    ? slave.InputRegisterValues.TryGetValue(address, out var v) ? v : (ushort)0
                    : slave.HoldingRegisterValues.TryGetValue(address, out var v2) ? v2 : (ushort)0;
        }

        return SimulatorTypedValue.Decode(words, _config.WordOrder, row.DataType);
    }

    /// <summary>主站写入后：更新从站级稀疏存储并刷新同区相关行</summary>
    private void OnDataChanged(byte unitId, ModbusFunctionCode area, IReadOnlyList<int> addresses)
        => Dispatcher.UIThread.Post(() => SyncExternalValues(unitId, area, addresses));

    private void SyncExternalValues(byte unitId, ModbusFunctionCode area, IReadOnlyList<int> addresses)
    {
        if (!_server.IsRunning)
        {
            return;
        }

        var slave = FindSlave(unitId);
        if (slave is null)
        {
            return;
        }

        foreach (var address in addresses)
        {
            var addr = (ushort)address;
            if (area == ModbusFunctionCode.ReadCoils)
            {
                slave.CoilValues[addr] = _server.ReadCoil(unitId, addr);
            }
            else if (area == ModbusFunctionCode.ReadHoldingRegisters)
            {
                slave.HoldingRegisterValues[addr] = _server.ReadRegister(unitId, addr);
            }
        }

        RefreshRowsForArea(unitId, area);
        NotifyExternalPointChanges(unitId, area);
        _page.RaiseProjectChanged();
    }

    /// <summary>刷新同从站同区的全部行（按各自类型重新解码）</summary>
    private void RefreshRowsForArea(byte unitId, ModbusFunctionCode area)
    {
        foreach (var kv in _rowIndex)
        {
            if (kv.Key.Unit == unitId && kv.Key.Area == area)
            {
                RefreshRow(kv.Value);
            }
        }
    }

    private void RefreshRow(SimulatorRegisterRow row)
    {
        if (row.IsBit)
        {
            var value = ReadBit(row);
            row.SetValues(value, value ? "1" : "0");
        }
        else
        {
            row.SetValues(false, DecodeRowText(row));
        }
    }

    private bool ReadBit(SimulatorRegisterRow row)
    {
        if (IsRunning)
        {
            return row.FunctionCode == ModbusFunctionCode.ReadCoils
                ? _server.ReadCoil(row.SlaveId, row.Address)
                : _server.ReadDiscreteInput(row.SlaveId, row.Address);
        }

        var slave = FindSlave(row.SlaveId);
        if (slave is null)
        {
            return false;
        }

        return row.FunctionCode == ModbusFunctionCode.ReadCoils
            ? slave.CoilValues.TryGetValue(row.Address, out var v) && v
            : slave.DiscreteInputValues.TryGetValue(row.Address, out var v2) && v2;
    }

    /// <summary>启动后把从站级稀疏存储写入运行缓冲</summary>
    private void ApplyPersistedValues()
    {
        foreach (var slave in _config.Slaves)
        {
            foreach (var kv in slave.CoilValues)
            {
                _server.WriteCoil(slave.UnitId, kv.Key, kv.Value);
            }

            foreach (var kv in slave.DiscreteInputValues)
            {
                _server.WriteDiscreteInput(slave.UnitId, kv.Key, kv.Value);
            }

            foreach (var kv in slave.InputRegisterValues)
            {
                _server.WriteInputRegister(slave.UnitId, kv.Key, kv.Value);
            }

            foreach (var kv in slave.HoldingRegisterValues)
            {
                _server.WriteRegister(slave.UnitId, kv.Key, kv.Value);
            }
        }
    }

    #endregion

    #region 点位脚本运行

    /// <summary>启动随机变化与延迟动作节拍</summary>
    private void StartPointScripts()
    {
        ScriptStatusText = null;
        ScriptNow = DateTimeOffset.Now;
        RefreshPointValueCache();
        RebuildScriptEngine();
        _scriptEngine?.Start(DateTimeOffset.Now);
        if (_scriptTimer is null)
        {
            _scriptTimer = new System.Threading.Timer(
                _ => Dispatcher.UIThread.Post(() => TickPointScripts()),
                null,
                TimeSpan.FromMilliseconds(50),
                TimeSpan.FromMilliseconds(50));
        }
        else
        {
            _scriptTimer.Change(TimeSpan.Zero, TimeSpan.FromMilliseconds(50));
        }
    }

    /// <summary>停止脚本运行时并取消待执行动作</summary>
    private void StopPointScripts()
    {
        _scriptTimer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _scriptEngine?.Stop();
        lock (_scriptSaveSync)
        {
            if (_runtimeSaveDirty)
            {
                _runtimeSaveDirty = false;
                _page.RaiseProjectChanged();
            }
        }
    }

    /// <summary>点位脚本配置或点位集合变化后立即重建运行时</summary>
    public void RefreshPointScripts()
    {
        RefreshPointValueCache();
        RebuildScriptEngine();
        ScriptNow = DateTimeOffset.Now;
        if (IsRunning)
        {
            _scriptEngine?.Start(ScriptNow);
        }
    }

    /// <summary>处理脚本到期动作；测试可直接传入时间</summary>
    public void TickPointScripts(DateTimeOffset? now = null)
    {
        ScriptNow = now ?? DateTimeOffset.Now;
        _scriptEngine?.Tick(now ?? DateTimeOffset.Now);
    }

    /// <summary>按当前点位配置重建脚本引擎；规则编辑、点位增删后立即生效</summary>
    private void RebuildScriptEngine()
    {
        var definitions = _config.Points
            .Where(point => point.Script is not null)
            .Select(point => new SimulatedPointScriptDefinition(GetPointKey(point), point.Script!) { Name = point.Name });
        var engine = new SimulatorPointScriptEngine(_scriptRuntime, definitions);
        engine.ScriptValueChanged += OnScriptValueChanged;
        _scriptEngine = engine;
    }

    /// <summary>脚本写入目标变化后继续触发目标点位自身规则</summary>
    private void OnScriptValueChanged(SimulatorPointKey key, decimal oldValue, decimal newValue, int depth)
    {
        _pointValues[key] = newValue;
        _scriptEngine?.HandleValueChanged(key, oldValue, newValue, ScriptNow, depth);
    }

    /// <summary>人工或一键脚本写入后触发源点位规则</summary>
    private void NotifyScriptValueChanged(SimulatorRegisterRow row, decimal oldValue, int depth = 0)
    {
        var key = GetPointKey(row);
        if (!TryGetPointValue(row, out var newValue) || oldValue == newValue)
        {
            return;
        }

        _pointValues[key] = newValue;
        _scriptEngine?.HandleValueChanged(key, oldValue, newValue, ScriptNow, depth);
    }

    /// <summary>主站写入原始区后，比较受影响点位缓存并触发规则</summary>
    private void NotifyExternalPointChanges(byte unitId, ModbusFunctionCode area)
    {
        foreach (var kv in _rowIndex)
        {
            if (kv.Key.Unit != unitId || kv.Key.Area != area)
            {
                continue;
            }

            var row = kv.Value;
            var key = GetPointKey(row);
            var oldValue = _pointValues.TryGetValue(key, out var cached) ? cached : 0m;
            if (TryGetPointValue(row, out var newValue) && oldValue != newValue)
            {
                _pointValues[key] = newValue;
                _scriptEngine?.HandleValueChanged(key, oldValue, newValue, ScriptNow, 0);
            }
        }
    }

    /// <summary>初始化点位值缓存，主站写入变化比较依赖该缓存</summary>
    private void RefreshPointValueCache()
    {
        _pointValues.Clear();
        foreach (var row in Rows)
        {
            _pointValues[GetPointKey(row)] = TryGetPointValue(row, out var value) ? value : 0m;
        }
    }

    private void UpdatePointValueCache(SimulatorRegisterRow row)
    {
        if (TryGetPointValue(row, out var value))
        {
            _pointValues[GetPointKey(row)] = value;
        }
    }

    private void RemovePointValueCache(SimulatedPointConfig point)
        => _pointValues.Remove(GetPointKey(point.UnitId, point.FunctionCode, point.DataType, point.Address));

    /// <summary>一键脚本写入位区并立即触发目标点位的规则</summary>
    internal void ApplyScriptValue(SimulatorRegisterRow row, bool value)
    {
        var oldValue = TryGetPointValue(row, out var previous) ? previous : 0m;
        WriteBitValue(row, value);
        UpdatePointValueCache(row);
        NotifyScriptValueChanged(row, oldValue);
    }

    /// <summary>一键脚本写入寄存器并立即触发目标点位的规则</summary>
    internal void ApplyScriptValue(SimulatorRegisterRow row, ushort[] words)
    {
        var oldValue = TryGetPointValue(row, out var previous) ? previous : 0m;
        WriteTypedValue(row, words);
        UpdatePointValueCache(row);
        NotifyScriptValueChanged(row, oldValue);
    }

    private static SimulatorPointKey GetPointKey(
        byte unitId,
        ModbusFunctionCode functionCode,
        RegisterDataType dataType,
        ushort address)
        => new(unitId, functionCode, dataType, address);

    private static SimulatorPointKey GetPointKey(SimulatedPointConfig point)
        => GetPointKey(point.UnitId, point.FunctionCode, point.DataType, point.Address);

    private static SimulatorPointKey GetPointKey(SimulatorRegisterRow row)
        => GetPointKey(row.SlaveId, row.FunctionCode, row.DataType, row.Address);

    /// <summary>读取点位类型化数值；Bool 映射为 0/1</summary>
    private bool TryGetPointValue(SimulatorRegisterRow row, out decimal value)
    {
        value = 0m;
        if (row.IsBit)
        {
            value = ReadBit(row) ? 1m : 0m;
            return true;
        }

        return TryParseTypedNumber(DecodeRowText(row), row.DataType, out value);
    }

    /// <summary>校验 decimal 值能否按点位类型写入</summary>
    private bool TryEncodePointValue(SimulatorRegisterRow row, decimal value)
    {
        if (row.IsBit)
        {
            return value is 0m or 1m;
        }

        return SimulatorTypedValue.Encode(value, _config.WordOrder, row.DataType) is not null;
    }

    /// <summary>写入 decimal 值；目标点位存在且值合法才写入</summary>
    private bool TryWritePointValue(SimulatorPointKey key, decimal value)
    {
        var row = FindRegisterRow(key.Unit, key.FunctionCode, key.DataType, key.Address);
        if (row is null || !TryEncodePointValue(row, value))
        {
            return false;
        }

        if (row.IsBit)
        {
            WriteBitValue(row, value == 1m);
        }
        else
        {
            WriteTypedValue(row, SimulatorTypedValue.Encode(value, _config.WordOrder, row.DataType)!);
        }

        UpdatePointValueCache(row);
        return true;
    }

    /// <summary>脚本值变化按 1 秒节流保存，避免高频随机变化反复写工程文件</summary>
    private void RaiseScriptChanged()
    {
        lock (_scriptSaveSync)
        {
            var elapsed = Environment.TickCount64 - _lastRuntimeSaveAt;
            if (elapsed >= 1000)
            {
                _runtimeSaveDirty = false;
                _lastRuntimeSaveAt = Environment.TickCount64;
                _page.RaiseProjectChanged();
                return;
            }

            _runtimeSaveDirty = true;
            var delay = (int)Math.Max(1, 1000 - elapsed);
            if (_runtimeSaveTimer is not null)
            {
                _runtimeSaveTimer.Change(TimeSpan.FromMilliseconds(delay), Timeout.InfiniteTimeSpan);
                return;
            }

            _runtimeSaveTimer = new System.Threading.Timer(
                _ =>
                {
                    bool save;
                    lock (_scriptSaveSync)
                    {
                        save = _runtimeSaveDirty;
                        if (save)
                        {
                            _runtimeSaveDirty = false;
                            _lastRuntimeSaveAt = Environment.TickCount64;
                        }
                    }

                    if (save)
                    {
                        Dispatcher.UIThread.Post(_page.RaiseProjectChanged);
                    }
                },
                null,
                TimeSpan.FromMilliseconds(delay),
                Timeout.InfiniteTimeSpan);
        }
    }

    private static bool TryParseTypedNumber(string? text, RegisterDataType type, out decimal value)
    {
        value = 0m;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        try
        {
            if (type == RegisterDataType.Bool)
            {
                switch (text.Trim().ToLowerInvariant())
                {
                    case "0":
                    case "false":
                        value = 0m;
                        return true;
                    case "1":
                    case "true":
                        value = 1m;
                        return true;
                    default:
                        return false;
                }
            }

            value = type switch
            {
                RegisterDataType.Int16 => short.Parse(text, System.Globalization.CultureInfo.InvariantCulture),
                RegisterDataType.UInt16 => ushort.Parse(text, System.Globalization.CultureInfo.InvariantCulture),
                RegisterDataType.Int32 => int.Parse(text, System.Globalization.CultureInfo.InvariantCulture),
                RegisterDataType.UInt32 => uint.Parse(text, System.Globalization.CultureInfo.InvariantCulture),
                RegisterDataType.Int64 => long.Parse(text, System.Globalization.CultureInfo.InvariantCulture),
                RegisterDataType.UInt64 => ulong.Parse(text, System.Globalization.CultureInfo.InvariantCulture),
                _ => decimal.Parse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture),
            };
            return true;
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException)
        {
            return false;
        }
    }

    private sealed class SimulatorPointScriptRuntimeBridge(VirtualPlcViewModel owner) : ISimulatorPointScriptRuntime
    {
        public bool IsRunning => owner.IsRunning;

        public bool TryGetPoint(SimulatorPointKey key, out SimulatorScriptPointSnapshot point)
        {
            point = new SimulatorScriptPointSnapshot(key, 0m);
            var row = owner.FindRegisterRow(key.Unit, key.FunctionCode, key.DataType, key.Address);
            if (row is null || !owner.TryGetPointValue(row, out var value))
            {
                return false;
            }

            point = new SimulatorScriptPointSnapshot(key, value);
            return true;
        }

        public bool CanWritePoint(SimulatorPointKey key, decimal value)
        {
            var row = owner.FindRegisterRow(key.Unit, key.FunctionCode, key.DataType, key.Address);
            return row is not null && owner.TryEncodePointValue(row, value);
        }

        public bool TryWritePoint(SimulatorPointKey key, decimal value, out decimal oldValue, out decimal newValue)
        {
            oldValue = 0m;
            newValue = 0m;
            var row = owner.FindRegisterRow(key.Unit, key.FunctionCode, key.DataType, key.Address);
            if (row is null
                || !owner.TryEncodePointValue(row, value)
                || !owner.TryGetPointValue(row, out oldValue))
            {
                return false;
            }

            if (!owner.TryWritePointValue(key, value) || !owner.TryGetPointValue(row, out newValue))
            {
                return false;
            }

            return true;
        }

        public void ReportFailure(string message)
        {
            if (!string.Equals(owner.ScriptStatusText, message, StringComparison.Ordinal))
            {
                owner.ScriptStatusText = message;
            }
        }

        public void RaiseChanged() => owner.RaiseScriptChanged();
    }

    #endregion
    #region 展示重建

    private void RebuildRows()
    {
        Rows.Clear();
        _rowIndex.Clear();
        var areaOrder = AreaOptions.Select((area, index) => (area, index)).ToDictionary(x => x.area, x => x.index);
        foreach (var point in _config.Points
                     .OrderBy(p => p.UnitId)
                     .ThenBy(p => areaOrder[p.FunctionCode])
                     .ThenBy(p => p.Address)
                     .ThenBy(p => p.DataType))
        {
            var slave = EnsureStorage(point.UnitId);
            var row = CreateRow(slave, point);
            Rows.Add(row);
            _rowIndex[(point.UnitId, point.FunctionCode, point.DataType, point.Address)] = row;
        }
    }

    private SimulatorRegisterRow CreateRow(SimulatedSlaveStorageConfig slave, SimulatedPointConfig point)
    {
        var isBit = point.FunctionCode is ModbusFunctionCode.ReadCoils or ModbusFunctionCode.ReadDiscreteInputs;
        if (isBit)
        {
            var boolValue = IsRunning
                ? point.FunctionCode == ModbusFunctionCode.ReadCoils
                    ? _server.ReadCoil(slave.UnitId, point.Address)
                    : _server.ReadDiscreteInput(slave.UnitId, point.Address)
                : point.FunctionCode == ModbusFunctionCode.ReadCoils
                    ? slave.CoilValues.TryGetValue(point.Address, out var v) && v
                    : slave.DiscreteInputValues.TryGetValue(point.Address, out var v2) && v2;
            SimulatorRegisterRow? row = null;
            row = new SimulatorRegisterRow(
                this,
                slave.UnitId,
                point.FunctionCode,
                RegisterDataType.Bool,
                point.Address,
                point.Name,
                boolValue,
                boolValue ? "1" : "0",
                () => RemovePoint(point),
                () => _page.OpenPointScriptCommand.Execute(row!));
            return row!;
        }

        var words = new ushort[RegisterDataTypeInfo.RegisterCount(point.DataType)];
        for (var i = 0; i < words.Length; i++)
        {
            var address = (ushort)(point.Address + i);
            words[i] = IsRunning
                ? point.FunctionCode == ModbusFunctionCode.ReadInputRegisters
                    ? _server.ReadInputRegister(slave.UnitId, address)
                    : _server.ReadRegister(slave.UnitId, address)
                : point.FunctionCode == ModbusFunctionCode.ReadInputRegisters
                    ? slave.InputRegisterValues.TryGetValue(address, out var v) ? v : (ushort)0
                    : slave.HoldingRegisterValues.TryGetValue(address, out var v2) ? v2 : (ushort)0;
        }

        var text = SimulatorTypedValue.Decode(words, _config.WordOrder, point.DataType);
        SimulatorRegisterRow? createdRow = null;
        createdRow = new SimulatorRegisterRow(
            this,
            slave.UnitId,
            point.FunctionCode,
            point.DataType,
            point.Address,
            point.Name,
            false,
            text,
            () => RemovePoint(point),
            () => _page.OpenPointScriptCommand.Execute(createdRow!));
        return createdRow!;
    }

    #endregion
    #region 导出与生命周期

    /// <summary>导出当前卡片配置（直接返回被持续更新的配置对象）</summary>
    public SimulatedServerConfig ExportConfig() => _config;

    public override void Dispose()
    {
        StopPointScripts();
        _server.DataChanged -= OnDataChanged;
        _server.Dispose();
        base.Dispose();
    }

    #endregion
}

/// <summary>虚拟 PLC 运行状态（驱动状态点颜色）</summary>
public enum VirtualPlcStatus
{
    /// <summary>已停止</summary>
    Stopped,

    /// <summary>运行中</summary>
    Running,

    /// <summary>启动失败</summary>
    Failed,
}

/// <summary>PLC模拟器页：多虚拟 PLC 管理、标签筛选与类型化寄存器表</summary>
public sealed partial class PlcSimulatorViewModel : LocalizationAwareViewModelBase, IDisposable
{
    #region 字段与构造

    private readonly IDialogService _dialogService;
    private readonly ISerialPortEnumerator _portEnumerator;

    /// <summary>模拟器配置变化（通知外壳保存工程）</summary>
    public event EventHandler? ProjectChanged;

    /// <summary>串口枚举器由 DI 注入（桌面端为带友好名的实现）；未提供时回退系统实现，移动端由枚举器按能力返回空列表</summary>
    public PlcSimulatorViewModel(IDialogService dialogService, PollerProject project, ISerialPortEnumerator? portEnumerator = null)
    {
        _dialogService = dialogService;
        _portEnumerator = portEnumerator ?? new SystemSerialPortEnumerator();
        foreach (var server in project.Simulator.Servers)
        {
            Plcs.Add(new VirtualPlcViewModel(this, server));
        }

        foreach (var script in project.Simulator.WriteScripts)
        {
            WriteScripts.Add(new SimulatorWriteScriptViewModel(this, script));
        }

        SelectedWriteScript = WriteScripts.FirstOrDefault();
        RefreshWritePointOptions();

        PointTargetPlc = Plcs.FirstOrDefault();
        RefreshTagFilters();
        RefreshWritePointOptions();
        RefreshAggregates();
        ApplyFilter();
    }

    #endregion

    #region 虚拟 PLC 集合与筛选

    /// <summary>虚拟 PLC 卡片集合</summary>
    public ObservableCollection<VirtualPlcViewModel> Plcs { get; } = [];

    /// <summary>筛选后展示的虚拟 PLC 卡片</summary>
    public ObservableCollection<VirtualPlcViewModel> FilteredPlcs { get; } = [];

    /// <summary>标签筛选项（多选过滤）</summary>
    public ObservableCollection<TagFilterItem> TagFilters { get; } = [];

    /// <summary>标签筛选摘要文本</summary>
    public string TagFilterSummary
    {
        get
        {
            var selected = TagFilters.Where(t => t.IsChecked).Select(t => t.Name).ToList();
            return selected.Count == 0 ? LangStrings.Get("Sim_TagAll") : string.Join(',', selected);
        }
    }

    /// <summary>是否存在虚拟 PLC</summary>
    public bool HasNoPlcs => Plcs.Count == 0;

    /// <summary>是否有虚拟 PLC 但筛选结果为空</summary>
    public bool HasNoMatches => Plcs.Count > 0 && FilteredPlcs.Count == 0;

    /// <summary>是否有卡片运行中</summary>
    [ObservableProperty]
    public partial bool IsAnyRunning { get; set; }

    /// <summary>顶部总状态文本</summary>
    [ObservableProperty]
    public partial string TotalStatusText { get; set; } = LangStrings.Get("Sim_TotalIdle");

    /// <summary>PLC 名称/标签搜索文本</summary>
    [ObservableProperty]
    public partial string PlcSearchText { get; set; } = string.Empty;

    partial void OnPlcSearchTextChanged(string value)
    {
        ApplyFilter();
        OnPropertyChanged(nameof(HasPlcSearchText));
    }

    /// <summary>是否有搜索关键字（清空按钮显隐）</summary>
    public bool HasPlcSearchText => PlcSearchText.Length > 0;

    /// <summary>清空搜索框</summary>
    [RelayCommand]
    private void ClearSearch() => PlcSearchText = string.Empty;

    /// <summary>汇总状态刷新（卡片启停与增删后调用）</summary>
    public void RefreshAggregates()
    {
        IsAnyRunning = Plcs.Any(p => p.IsRunning);
        TotalStatusText = LangStrings.Format("Sim_TotalStatus", Plcs.Count(p => p.IsRunning), Plcs.Count);
        OnPropertyChanged(nameof(HasNoPlcs));
        OnPropertyChanged(nameof(HasNoMatches));
        OnPropertyChanged(nameof(HasPlcs));
        OnPropertyChanged(nameof(TagFilterSummary));
    }

    [RelayCommand]
    private async Task StartAllAsync()
    {
        foreach (var plc in Plcs.ToList())
        {
            await plc.StartCommand.ExecuteAsync(null);
        }
    }

    [RelayCommand]
    private async Task StopAllAsync()
    {
        foreach (var plc in Plcs.ToList())
        {
            await plc.StopCommand.ExecuteAsync(null);
        }
    }

    /// <summary>删除虚拟 PLC（页面命令入口）</summary>
    [RelayCommand]
    private Task RemovePlcAsync(VirtualPlcViewModel? plc)
        => RemovePlcInternal(plc);

    /// <summary>删除虚拟 PLC（确认后级联删除从站、点位与数据；卡片命令与页面命令共用）</summary>
    internal async Task RemovePlcInternal(VirtualPlcViewModel? plc)
    {
        if (plc is null)
        {
            return;
        }

        var confirmed = await ConfirmAsync(
            LangStrings.Get("Sim_DeletePlcTitle"),
            LangStrings.Format("Sim_DeletePlcMessage", plc.Name));
        if (!confirmed)
        {
            return;
        }

        plc.Dispose();
        Plcs.Remove(plc);
        if (PointTargetPlc == plc)
        {
            PointTargetPlc = Plcs.FirstOrDefault();
        }

        RefreshTagFilters();
        RefreshWritePointOptions();
        RefreshAggregates();
        ApplyFilter();
        RefreshNewPlcValidation();
        RaiseProjectChanged();
    }

    /// <summary>供卡片调用的删除确认</summary>
    internal Task<bool> ConfirmAsync(string title, string message)
        => _dialogService.ShowConfirmAsync(title, message);

    #endregion

    #region 新建虚拟 PLC

    /// <summary>新建 PLC 名称输入</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewPlcNameError))]
    [NotifyPropertyChangedFor(nameof(CanAddPlc))]
    public partial string NewPlcName { get; set; } = string.Empty;

    /// <summary>新建 PLC 标签输入（逗号分隔）</summary>
    [ObservableProperty]
    public partial string NewPlcTags { get; set; } = string.Empty;

    /// <summary>已有标签建议选中项（追加到输入框）</summary>
    [ObservableProperty]
    public partial string? SelectedTagSuggestion { get; set; }

    /// <summary>已有标签候选</summary>
    public ObservableCollection<string> TagSuggestions { get; } = [];

    /// <summary>协议显示名（下拉，默认 Modbus Tcp，驱动参数区动态显隐）</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewPlcProtocol))]
    [NotifyPropertyChangedFor(nameof(NewPlcIsTcp))]
    [NotifyPropertyChangedFor(nameof(NewPlcIsRtu))]
    [NotifyPropertyChangedFor(nameof(NewPlcPortError))]
    [NotifyPropertyChangedFor(nameof(CanAddPlc))]
    public partial string NewPlcProtocolDisplay { get; set; } = ModbusTransportDisplay.Tcp;

    /// <summary>TCP 绑定地址（留空提交时默认 127.0.0.1）</summary>
    [ObservableProperty]
    public partial string NewPlcHost { get; set; } = "127.0.0.1";

    /// <summary>TCP 端口（桌面默认 Modbus 标准 502；移动系统不允许普通应用绑定 1024 以下端口，默认 1502）</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewPlcPortError))]
    [NotifyPropertyChangedFor(nameof(CanAddPlc))]
    public partial string NewPlcPort { get; set; } = FormFactor.IsMobileOS ? "1502" : "502";

    /// <summary>RTU 串口名</summary>
    [ObservableProperty]
    public partial string NewPlcPortName { get; set; } = "COM1";

    /// <summary>RTU 波特率（默认 9600）</summary>
    [ObservableProperty]
    public partial string NewPlcBaudRate { get; set; } = "9600";

    /// <summary>RTU 校验位</summary>
    [ObservableProperty]
    public partial SerialParity NewPlcParity { get; set; } = SerialParity.None;

    /// <summary>RTU 停止位</summary>
    [ObservableProperty]
    public partial SerialStopBits NewPlcStopBits { get; set; } = SerialStopBits.One;

    /// <summary>数据顺序（PLC 级，决定全部点位解码/编码字序）</summary>
    [ObservableProperty]
    public partial RegisterWordOrder NewPlcWordOrder { get; set; } = RegisterWordOrder.ABCD;

    /// <summary>响应从站上限输入（1-247，默认 32）</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewPlcMaxUnitError))]
    [NotifyPropertyChangedFor(nameof(CanAddPlc))]
    public partial string NewPlcMaxUnitText { get; set; } = SimulatedPlcServer.DefaultMaxResponsiveUnitId.ToString();

    /// <summary>新建状态提示</summary>
    [ObservableProperty]
    public partial string? AddPlcStatusText { get; set; }

    /// <summary>新建协议枚举（由显示名映射）</summary>
    public ModbusTransport NewPlcProtocol => ModbusTransportDisplay.ToTransport(NewPlcProtocolDisplay);

    /// <summary>TCP 参数区显隐</summary>
    public bool NewPlcIsTcp => NewPlcProtocol == ModbusTransport.Tcp;

    /// <summary>RTU 参数区显隐</summary>
    public bool NewPlcIsRtu => NewPlcProtocol == ModbusTransport.Rtu;

    /// <summary>系统可用串口（RTU 串口名下拉候选，支持手动输入兜底）；切到 RTU 时才枚举，避免构造期触发串口扫描</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> SerialPortNames { get; set; } = [];

    partial void OnNewPlcProtocolDisplayChanged(string value)
    {
        if (NewPlcIsRtu)
        {
            SerialPortNames = [.. _portEnumerator.GetPorts().Select(static port => port.PortName)];
        }
    }

    /// <summary>ComboBox 选项：协议显示名</summary>
    public static string[] ProtocolDisplayOptions { get; } = ModbusTransportDisplay.All;

    /// <summary>ComboBox 选项：校验位</summary>
    public static SerialParity[] ParityOptions { get; } = [SerialParity.None, SerialParity.Even, SerialParity.Odd];

    /// <summary>ComboBox 选项：停止位</summary>
    public static SerialStopBits[] StopBitsOptions { get; } = [SerialStopBits.One, SerialStopBits.Two];

    /// <summary>ComboBox 选项：寄存器排列方式</summary>
    public static RegisterWordOrder[] WordOrderOptions { get; } =
    [
        RegisterWordOrder.ABCD,
        RegisterWordOrder.BADC,
        RegisterWordOrder.CDAB,
        RegisterWordOrder.DCBA,
    ];

    partial void OnSelectedTagSuggestionChanged(string? value)
    {
        // 选中已有标签后追加到输入框，避免覆盖已输入内容
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        var tags = ParseTags(NewPlcTags);
        if (!tags.Contains(value, StringComparer.Ordinal))
        {
            tags.Add(value);
        }

        NewPlcTags = string.Join(',', tags);
        SelectedTagSuggestion = null;
    }

    /// <summary>新建 PLC：名称行内错误（空 / 重名；通过为 null）</summary>
    public string? NewPlcNameError
    {
        get
        {
            var name = NewPlcName.Trim();
            return name.Length == 0
                ? LangStrings.Get("Sim_PlcNameRequired")
                : Plcs.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                    ? LangStrings.Get("Sim_PlcNameExists")
                    : null;
        }
    }

    /// <summary>新建 PLC：TCP 端口行内错误（范围 / 已被占用；RTU 或通过为 null）</summary>
    public string? NewPlcPortError
    {
        get
        {
            if (!NewPlcIsTcp)
            {
                return null;
            }

            if (!int.TryParse(NewPlcPort.Trim(), out var port) || port is < 1 or > 65535)
            {
                return LangStrings.Get("Sim_PortInvalid");
            }

            // 移动系统（Android / iOS）上普通应用绑定 1024 以下的特权端口会被内核拒绝，提交前就拦住
            if (FormFactor.IsMobileOS && port < 1024)
            {
                return LangStrings.Get("Sim_PortPrivilegedMobile");
            }

            return Plcs.Where(p => p.IsTcp).Any(p => p.ExportConfig().Port == port)
                ? LangStrings.Get("Sim_PortExists")
                : null;
        }
    }

    /// <summary>新建 PLC：响应从站上限行内错误（通过为 null）</summary>
    public string? NewPlcMaxUnitError
        => int.TryParse(NewPlcMaxUnitText.Trim(), out var maxUnit) && maxUnit is >= 1 and <= 247
            ? null
            : LangStrings.Get("Sim_MaxUnitInvalid");

    /// <summary>新建 PLC 表单是否可提交（名称 / 上限 / TCP 端口行内校验全部通过）</summary>
    public bool CanAddPlc => NewPlcNameError is null && NewPlcMaxUnitError is null && NewPlcPortError is null;

    // PLC 增删后重名 / 端口占用的行内错误需要重新计算
    private void RefreshNewPlcValidation()
    {
        OnPropertyChanged(nameof(NewPlcNameError));
        OnPropertyChanged(nameof(NewPlcPortError));
        OnPropertyChanged(nameof(CanAddPlc));
    }

    /// <summary>新建虚拟 PLC（名称/端口唯一、RTU 参数校验通过后创建卡片）</summary>
    [RelayCommand]
    private void AddPlc()
    {
        AddPlcStatusText = null;

        // 行内校验与提交同源：名称 / 从站上限 / TCP 端口任一未通过即拒绝，文案与行内提示一致
        if (NewPlcNameError is not null || NewPlcMaxUnitError is not null || (NewPlcIsTcp && NewPlcPortError is not null))
        {
            AddPlcStatusText = NewPlcNameError ?? NewPlcMaxUnitError ?? NewPlcPortError;
            return;
        }

        var name = NewPlcName.Trim();
        int.TryParse(NewPlcMaxUnitText.Trim(), out var maxUnit);
        var host = string.IsNullOrWhiteSpace(NewPlcHost) ? "127.0.0.1" : NewPlcHost.Trim();
        var port = 0;
        var portName = string.Empty;
        var baudRate = 0;
        if (NewPlcIsTcp)
        {
            int.TryParse(NewPlcPort.Trim(), out port);
        }
        else
        {
            portName = NewPlcPortName.Trim();
            if (portName.Length == 0)
            {
                AddPlcStatusText = LangStrings.Get("Sim_InvalidPortName");
                return;
            }

            if (!int.TryParse(NewPlcBaudRate.Trim(), out baudRate) || baudRate < 1)
            {
                AddPlcStatusText = LangStrings.Get("Sim_InvalidBaud");
                return;
            }
        }

        var config = new SimulatedServerConfig
        {
            Name = name,
            Tags = ParseTags(NewPlcTags),
            Protocol = NewPlcProtocol,
            Host = host,
            Port = port,
            PortName = portName,
            BaudRate = baudRate,
            Parity = NewPlcParity,
            StopBits = NewPlcStopBits,
            WordOrder = NewPlcWordOrder,
            MaxResponsiveUnitId = maxUnit,
        };
        var plc = new VirtualPlcViewModel(this, config);
        Plcs.Add(plc);
        PointTargetPlc ??= plc;
        RefreshWritePointOptions();
        NewPlcName = string.Empty;
        NewPlcTags = string.Empty;
        RefreshTagFilters();
        RefreshTagSuggestions();
        RefreshAggregates();
        ApplyFilter();
        AddPlcStatusText = LangStrings.Get("Sim_PlcAdded");
        RefreshNewPlcValidation();
        RaiseProjectChanged();
    }

    private static List<string> ParseTags(string text)
        => text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal)
            .ToList();

    private IEnumerable<string> EnumerateTagNames()
        => Plcs
            .SelectMany(p => p.Tags)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(t => t, StringComparer.Ordinal);

    #endregion
    #region 添加数据点位

    /// <summary>是否存在虚拟 PLC（点位操作可用性）</summary>
    public bool HasPlcs => Plcs.Count > 0;

    /// <summary>点位目标虚拟 PLC（下拉选择）</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAddPoints))]
    public partial VirtualPlcViewModel? PointTargetPlc { get; set; }

    /// <summary>点位从站号文本（1-247；从站存储不存在时自动创建）</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PointSlaveIdError))]
    [NotifyPropertyChangedFor(nameof(CanAddPoints))]
    public partial string PointSlaveIdText { get; set; } = "1";

    /// <summary>区类型下拉索引</summary>
    [ObservableProperty]
    public partial int PointAreaIndex { get; set; } = 2;

    /// <summary>点位数据类型（位区固定 Bool，寄存器区默认 Int16）</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PointTypeError))]
    [NotifyPropertyChangedFor(nameof(CanAddPoints))]
    public partial RegisterDataType PointDataType { get; set; } = RegisterDataType.Int16;

    /// <summary>点位名称输入（可选；批量添加按 名称-序号 展开）</summary>
    [ObservableProperty]
    public partial string PointNameText { get; set; } = string.Empty;

    /// <summary>批量添加起始地址文本</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PointStartError))]
    [NotifyPropertyChangedFor(nameof(CanAddPoints))]
    public partial string PointStartText { get; set; } = "0";

    /// <summary>批量添加数量文本（每个元素生成一个独立点位）</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PointCountError))]
    [NotifyPropertyChangedFor(nameof(CanAddPoints))]
    public partial string PointCountText { get; set; } = "10";

    /// <summary>添加点位：从站号行内错误（1-247；通过为 null）</summary>
    public string? PointSlaveIdError
        => byte.TryParse(PointSlaveIdText.Trim(), out var unitId) && unitId is >= 1 and <= 247
            ? null
            : LangStrings.Format("Val_SlaveIdRange", 1, 247);

    /// <summary>添加点位：起始地址行内错误（通过为 null）</summary>
    public string? PointStartError
        => ushort.TryParse(PointStartText.Trim(), out _) ? null : LangStrings.Get("Val_AddressRange");

    /// <summary>添加点位：数量行内错误（通过为 null）</summary>
    public string? PointCountError
        => ushort.TryParse(PointCountText.Trim(), out var count) && count > 0 ? null : LangStrings.Get("Val_CountRange");

    /// <summary>添加点位：数据类型与区类型是否匹配（位区仅 Bool、寄存器区不支持 Bool；通过为 null）</summary>
    public string? PointTypeError
    {
        get
        {
            var area = VirtualPlcViewModel.AreaOptions[Math.Clamp(PointAreaIndex, 0, VirtualPlcViewModel.AreaOptions.Count - 1)];
            var isBitArea = area is ModbusFunctionCode.ReadCoils or ModbusFunctionCode.ReadDiscreteInputs;
            return isBitArea != (PointDataType == RegisterDataType.Bool) ? LangStrings.Get("Mon_TypeMismatch") : null;
        }
    }

    /// <summary>添加点位表单是否可提交（已选目标 PLC 且各字段行内校验通过）</summary>
    public bool CanAddPoints
        => PointTargetPlc is not null
           && PointSlaveIdError is null
           && PointStartError is null
           && PointCountError is null
           && PointTypeError is null;

    /// <summary>点位操作状态提示</summary>
    [ObservableProperty]
    public partial string? PointStatusText { get; set; }

    /// <summary>数据类型可选项（与客户端读取区一致：固定全量，含 Bool）</summary>
    public static RegisterDataType[] PointDataTypeOptions { get; } =
    [
        RegisterDataType.Bool,
        RegisterDataType.Int16,
        RegisterDataType.UInt16,
        RegisterDataType.Int32,
        RegisterDataType.UInt32,
        RegisterDataType.Float32,
        RegisterDataType.Int64,
        RegisterDataType.UInt64,
        RegisterDataType.Float64,
    ];

    partial void OnPointAreaIndexChanged(int value)
    {
        // 位区固定 Bool；寄存器区从 Bool 切回时恢复 Int16
        if (value is 0 or 1)
        {
            PointDataType = RegisterDataType.Bool;
        }
        else if (PointDataType == RegisterDataType.Bool)
        {
            PointDataType = RegisterDataType.Int16;
        }

        // 数据类型未变化时（如从线圈切到离散输入）仍要刷新类型匹配校验
        OnPropertyChanged(nameof(PointTypeError));
        OnPropertyChanged(nameof(CanAddPoints));
    }

    /// <summary>向选中的虚拟 PLC 批量添加持久化点位</summary>
    [RelayCommand]
    private void AddPointsToPlc()
    {
        PointStatusText = null;

        var target = PointTargetPlc;
        if (target is null)
        {
            PointStatusText = LangStrings.Get("Sim_NoTarget");
            return;
        }

        // 行内校验与提交同源：任一字段未通过即拒绝，文案与桌面既有提示一致
        if (PointSlaveIdError is not null || PointStartError is not null || PointCountError is not null)
        {
            PointStatusText = LangStrings.Get("Sim_PointInvalid");
            return;
        }

        byte.TryParse(PointSlaveIdText.Trim(), out var unitId);
        ushort.TryParse(PointStartText.Trim(), out var start);
        ushort.TryParse(PointCountText.Trim(), out var count);

        var area = VirtualPlcViewModel.AreaOptions[Math.Clamp(PointAreaIndex, 0, VirtualPlcViewModel.AreaOptions.Count - 1)];
        var error = target.TryAddPoints(unitId, area, PointDataType, start, count, PointNameText);
        if (error is not null)
        {
            PointStatusText = error;
        }
        else
        {
            PointNameText = string.Empty;
        }
    }

    #endregion
    #region 一键写入脚本

    /// <summary>一键写入脚本集合（可跨虚拟 PLC）</summary>
    public ObservableCollection<SimulatorWriteScriptViewModel> WriteScripts { get; } = [];

    /// <summary>可选点位集合（来自全部虚拟 PLC 的已配置数据行）</summary>
    public ObservableCollection<SimulatorWritePointViewModel> WritePointOptions { get; } = [];

    /// <summary>当前编辑的脚本</summary>
    [ObservableProperty]
    public partial SimulatorWriteScriptViewModel? SelectedWriteScript { get; set; }

    /// <summary>当前选择的点位</summary>
    [ObservableProperty]
    public partial SimulatorWritePointViewModel? SelectedWritePoint { get; set; }

    /// <summary>新建脚本名称输入</summary>
    [ObservableProperty]
    public partial string NewWriteScriptName { get; set; } = string.Empty;

    /// <summary>添加点位时同步输入的写入值；选择点位后先带出当前值</summary>
    [ObservableProperty]
    public partial string NewWriteStepValueText { get; set; } = string.Empty;

    /// <summary>脚本操作状态提示</summary>
    [ObservableProperty]
    public partial string? WriteScriptStatusText { get; set; }

    /// <summary>是否存在脚本</summary>
    public bool HasWriteScripts => WriteScripts.Count > 0;

    /// <summary>是否已选中脚本</summary>
    public bool HasSelectedWriteScript => SelectedWriteScript is not null;

    /// <summary>是否存在可选点位</summary>
    public bool HasWritePoints => WritePointOptions.Count > 0;

    /// <summary>语言热切换后刷新卡片、写入选项、脚本草稿与计算文案</summary>
    protected override void OnCultureChangedCore()
    {
        foreach (var plc in Plcs)
        {
            plc.RefreshLocalization();
        }

        foreach (var option in WritePointOptions)
        {
            option.RefreshLocalization();
        }

        SelectedScriptPoint?.RefreshLocalization();
        TotalStatusText = LangStrings.Format("Sim_TotalStatus", Plcs.Count(p => p.IsRunning), Plcs.Count);
        OnPropertyChanged(nameof(TagFilterSummary));
        OnPropertyChanged(nameof(NewWriteStepValuePlaceholder));
    }

    /// <summary>写入值输入提示；Bool 点位提示可接受的文本</summary>
    public string NewWriteStepValuePlaceholder => SelectedWritePoint?.Row.IsBit == true
        ? LangStrings.Get("Sim_BoolValuePlaceholder")
        : LangStrings.Get("Sim_WriteValuePlaceholder");

    partial void OnSelectedWritePointChanged(SimulatorWritePointViewModel? value)
    {
        NewWriteStepValueText = value?.Row.ValueText ?? string.Empty;
        OnPropertyChanged(nameof(NewWriteStepValuePlaceholder));
    }

    partial void OnSelectedWriteScriptChanged(SimulatorWriteScriptViewModel? value)
    {
        OnPropertyChanged(nameof(HasWriteScripts));
        OnPropertyChanged(nameof(HasSelectedWriteScript));
    }

    /// <summary>新建脚本（名称非空且工程内唯一）</summary>
    [RelayCommand]
    private void AddWriteScript()
    {
        WriteScriptStatusText = null;
        var name = NewWriteScriptName.Trim();
        if (name.Length == 0)
        {
            WriteScriptStatusText = LangStrings.Get("Sim_ScriptNameRequired");
            return;
        }

        if (WriteScripts.Any(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            WriteScriptStatusText = LangStrings.Get("Sim_ScriptNameExists");
            return;
        }

        var script = new SimulatorWriteScriptViewModel(this, new SimulatorWriteScriptConfig { Name = name });
        WriteScripts.Add(script);
        SelectedWriteScript = script;
        NewWriteScriptName = string.Empty;
        OnPropertyChanged(nameof(HasWriteScripts));
        WriteScriptStatusText = LangStrings.Get("Sim_ScriptAdded");
        RaiseProjectChanged();
    }

    /// <summary>删除脚本（确认后保留其引用的 PLC 与点位不变）</summary>
    [RelayCommand]
    private async Task RemoveWriteScriptAsync(SimulatorWriteScriptViewModel? script)
    {
        if (script is null)
        {
            return;
        }

        var confirmed = await ConfirmAsync(
            LangStrings.Get("Sim_DeleteScriptTitle"),
            LangStrings.Format("Sim_DeleteScriptMessage", script.Name));
        if (!confirmed)
        {
            return;
        }

        WriteScripts.Remove(script);
        if (SelectedWriteScript == script)
        {
            SelectedWriteScript = WriteScripts.FirstOrDefault();
        }

        OnPropertyChanged(nameof(HasWriteScripts));
        WriteScriptStatusText = LangStrings.Get("Sim_ScriptRemoved");
        RaiseProjectChanged();
    }

    /// <summary>向当前脚本添加选中的点位；添加前按目标 PLC 的类型与字序校验写入值</summary>
    [RelayCommand]
    private void AddWriteStep()
    {
        WriteScriptStatusText = null;
        if (SelectedWriteScript is null)
        {
            WriteScriptStatusText = LangStrings.Get("Sim_NoScript");
            return;
        }

        if (SelectedWritePoint is null)
        {
            WriteScriptStatusText = LangStrings.Get("Sim_NoWritePoint");
            return;
        }

        var point = SelectedWritePoint;
        var valueText = NewWriteStepValueText.Trim();
        var isValid = point.Row.IsBit
            ? RegisterPanelParse.TryParseBool(valueText, out _)
            : SimulatorTypedValue.Encode(valueText, point.Plc.WordOrder, point.Row.DataType) is not null;
        if (!isValid)
        {
            WriteScriptStatusText = LangStrings.Get("Sim_ScriptNewValueInvalid");
            return;
        }

        SelectedWriteScript.AddStep(new SimulatorWriteStepConfig
        {
            ServerName = point.Plc.Name,
            SlaveId = point.Row.SlaveId,
            FunctionCode = point.Row.FunctionCode,
            DataType = point.Row.DataType,
            Address = point.Row.Address,
            ValueText = valueText,
        });
        RaiseProjectChanged();
    }

    /// <summary>刷新可选点位并同步脚本步骤的失效状态</summary>
    public void RefreshWritePointOptions()
    {
        var selectedKey = SelectedWritePoint is null
            ? default((string, byte, ModbusFunctionCode, RegisterDataType, ushort)?)
            : GetPointKey(SelectedWritePoint);
        WritePointOptions.Clear();
        foreach (var plc in Plcs)
        {
            foreach (var row in plc.Rows)
            {
                WritePointOptions.Add(new SimulatorWritePointViewModel(plc, row));
            }
        }

        SelectedWritePoint = WritePointOptions.FirstOrDefault(p => GetPointKey(p) == selectedKey)
            ?? WritePointOptions.FirstOrDefault();
        OnPropertyChanged(nameof(HasWritePoints));
        foreach (var script in WriteScripts)
        {
            script.RefreshSteps();
        }
    }

    internal SimulatorWritePointViewModel? FindWritePoint(SimulatorWriteStepConfig config)
        => WritePointOptions.FirstOrDefault(p =>
            string.Equals(p.Plc.Name, config.ServerName, StringComparison.OrdinalIgnoreCase)
            && p.Row.SlaveId == config.SlaveId
            && p.Row.FunctionCode == config.FunctionCode
            && p.Row.DataType == config.DataType
            && p.Row.Address == config.Address);

    /// <summary>执行脚本：先整体校验全部步骤，通过后按列表顺序写入</summary>
    internal void ExecuteWriteScript(SimulatorWriteScriptViewModel? script)
    {
        WriteScriptStatusText = null;
        if (script is null)
        {
            WriteScriptStatusText = LangStrings.Get("Sim_NoScript");
            return;
        }

        if (script.Steps.Count == 0)
        {
            WriteScriptStatusText = LangStrings.Get("Sim_ScriptNoSteps");
            return;
        }

        var prepared = new List<PreparedWriteStep>();
        foreach (var step in script.Steps)
        {
            var stepVm = (SimulatorWriteStepViewModel)step;
            var point = FindWritePoint(stepVm.Config);
            if (point is null)
            {
                WriteScriptStatusText = LangStrings.Format("Sim_ScriptPointMissing", stepVm.Sequence);
                return;
            }

            if (point.Row.IsBit)
            {
                if (!RegisterPanelParse.TryParseBool(stepVm.ValueText, out var boolValue))
                {
                    WriteScriptStatusText = LangStrings.Format("Sim_ScriptStepValueInvalid", stepVm.Sequence);
                    return;
                }

                prepared.Add(new PreparedWriteStep(point, boolValue, []));
            }
            else
            {
                var words = SimulatorTypedValue.Encode(stepVm.ValueText, point.Plc.WordOrder, stepVm.Config.DataType);
                if (words is null)
                {
                    WriteScriptStatusText = LangStrings.Format("Sim_ScriptStepValueInvalid", stepVm.Sequence);
                    return;
                }

                prepared.Add(new PreparedWriteStep(point, false, words));
            }
        }

        try
        {
            foreach (var item in prepared)
            {
                if (item.Point.Row.IsBit)
                {
                    item.Point.Plc.ApplyScriptValue(item.Point.Row, item.BoolValue);
                }
                else
                {
                    item.Point.Plc.ApplyScriptValue(item.Point.Row, item.Words);
                }
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException)
        {
            WriteScriptStatusText = LangStrings.Format("Sim_ScriptPartialFailed", script.Name, ex.Message);
            RaiseProjectChanged();
            return;
        }

        WriteScriptStatusText = null;
        RaiseProjectChanged();
    }

    private static (string ServerName, byte Unit, ModbusFunctionCode Area, RegisterDataType Type, ushort Address) GetPointKey(
        SimulatorWritePointViewModel point)
        => (point.Plc.Name, point.Row.SlaveId, point.Row.FunctionCode, point.Row.DataType, point.Row.Address);

    private sealed record PreparedWriteStep(
        SimulatorWritePointViewModel Point,
        bool BoolValue,
        ushort[] Words);

    #endregion
    #region 筛选

    private void RefreshTagFilters()
    {
        var checkedNames = TagFilters.Where(t => t.IsChecked).Select(t => t.Name).ToHashSet();
        TagFilters.Clear();
        foreach (var tag in EnumerateTagNames())
        {
            var item = new TagFilterItem(tag) { IsChecked = checkedNames.Contains(tag) };
            item.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(TagFilterItem.IsChecked))
                {
                    ApplyFilter();
                    OnPropertyChanged(nameof(TagFilterSummary));
                }
            };
            TagFilters.Add(item);
        }
    }

    private void RefreshTagSuggestions()
    {
        TagSuggestions.Clear();
        foreach (var tag in EnumerateTagNames())
        {
            TagSuggestions.Add(tag);
        }
    }

    /// <summary>按勾选标签与名称/标签关键字过滤展示的虚拟 PLC（关键字不区分大小写包含匹配）</summary>
    private void ApplyFilter()
    {
        var selectedTags = TagFilters.Where(t => t.IsChecked).Select(t => t.Name).ToHashSet(StringComparer.Ordinal);
        var keyword = PlcSearchText.Trim();

        FilteredPlcs.Clear();
        foreach (var plc in Plcs)
        {
            var matchesTag = selectedTags.Count == 0 || plc.Tags.Any(selectedTags.Contains);
            var matchesKeyword = keyword.Length == 0
                || plc.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                || plc.Tags.Any(t => t.Contains(keyword, StringComparison.OrdinalIgnoreCase));
            if (matchesTag && matchesKeyword)
            {
                FilteredPlcs.Add(plc);
            }
        }

        OnPropertyChanged(nameof(HasNoPlcs));
        OnPropertyChanged(nameof(HasNoMatches));
    }

    /// <summary>外部强制刷新过滤（搜索框 TextChanged 兜底路径）</summary>
    public void RefreshFilter() => ApplyFilter();

    #endregion

    #region 导出与生命周期

    /// <summary>导出模拟器配置（保存工程用）</summary>
    public SimulatorConfig ExportSimulatorConfig()
        => new()
        {
            Servers = Plcs.Select(p => p.ExportConfig()).ToList(),
            WriteScripts = WriteScripts.Select(s => s.Config).ToList(),
        };

    /// <summary>点位脚本弹框是否打开</summary>
    [ObservableProperty]
    public partial bool IsPointScriptDialogOpen { get; set; }

    /// <summary>当前编辑的点位脚本草稿</summary>
    [ObservableProperty]
    public partial PointScriptEditorViewModel? SelectedScriptPoint { get; set; }

    /// <summary>打开点位脚本弹框</summary>
    [RelayCommand]
    private void OpenPointScript(SimulatorRegisterRow? row)
    {
        if (row is null)
        {
            return;
        }

        var plc = Plcs.FirstOrDefault(p => p.Rows.Contains(row));
        if (plc is null)
        {
            return;
        }

        var point = plc.ExportConfig().Points.FirstOrDefault(p =>
            p.UnitId == row.SlaveId
            && p.FunctionCode == row.FunctionCode
            && p.DataType == row.DataType
            && p.Address == row.Address);
        if (point is null)
        {
            return;
        }

        SelectedScriptPoint = new PointScriptEditorViewModel(
            this,
            plc,
            row,
            point,
            () =>
            {
                IsPointScriptDialogOpen = false;
                SelectedScriptPoint = null;
            });
        IsPointScriptDialogOpen = true;
    }

    /// <summary>保存点位脚本并立即重建运行时</summary>
    public void ApplyPointScript(
        VirtualPlcViewModel plc,
        SimulatedPointConfig point,
        SimulatedPointScriptConfig? script)
    {
        point.Script = script;
        plc.RefreshPointScripts();
        RaiseProjectChanged();
    }

    /// <summary>通知外壳保存工程</summary>
    public void RaiseProjectChanged()
        => ProjectChanged?.Invoke(this, EventArgs.Empty);

    public override void Dispose()
    {
        foreach (var plc in Plcs)
        {
            plc.Dispose();
        }

        base.Dispose();
    }

    #endregion
}
