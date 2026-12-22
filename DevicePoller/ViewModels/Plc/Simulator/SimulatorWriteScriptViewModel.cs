using CommunityToolkit.Mvvm.ComponentModel;
using DevicePoller.Core.Configuration;
using DevicePoller.ViewModels.Base;

namespace DevicePoller.ViewModels.Plc;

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
