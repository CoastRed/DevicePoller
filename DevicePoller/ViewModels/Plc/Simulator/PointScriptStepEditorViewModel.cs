using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Core.Configuration;
using DevicePoller.Core.Modbus;
using DevicePoller.Localization;
using System.Collections.ObjectModel;
using DevicePoller.Core.Modbus.Simulator;
using DevicePoller.ViewModels.Base;

namespace DevicePoller.ViewModels.Plc;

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
