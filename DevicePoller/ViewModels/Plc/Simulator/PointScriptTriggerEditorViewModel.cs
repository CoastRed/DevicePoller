using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using DevicePoller.Localization;
using System.Collections.ObjectModel;
using DevicePoller.Core.Modbus.Simulator;
using DevicePoller.ViewModels.Base;

namespace DevicePoller.ViewModels.Plc;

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
