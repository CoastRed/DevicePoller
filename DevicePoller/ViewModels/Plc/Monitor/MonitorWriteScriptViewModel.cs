using CommunityToolkit.Mvvm.ComponentModel;
using DevicePoller.Core.Configuration;
using DevicePoller.ViewModels.Base;

namespace DevicePoller.ViewModels.Plc;

/// <summary>一键写入脚本：可跨连接按步骤顺序写入多个监控点位</summary>
public sealed partial class MonitorWriteScriptViewModel : WriteScriptViewModelBase
{
    #region 字段与构造

    private readonly PlcMonitorViewModel _page;

    internal MonitorWriteScriptViewModel(PlcMonitorViewModel page, MonitorWriteScriptConfig config)
    {
        _page = page;
        Config = config;
        Name = config.Name;
        foreach (var step in config.Steps)
        {
            AddStep(new MonitorWriteStepViewModel(this, step));
        }
    }

    internal MonitorWriteScriptConfig Config { get; }

    /// <summary>脚本名称</summary>
    [ObservableProperty]
    public partial string Name { get; set; }

    protected override string StepCountKey => "Mon_ScriptStepCount";
    partial void OnNameChanged(string value) => OnNameChangedCore(value);

    #endregion

    #region 基类钩子与步骤管理

    /// <summary>执行脚本（页面实现写入引擎）</summary>
    protected override Task ExecuteCore() => _page.ExecuteWriteScriptAsync(this);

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
        => Config.Steps.Remove(((MonitorWriteStepViewModel)step).Config);

    /// <summary>添加步骤：先写入配置再交由基类刷新序号</summary>
    internal void AddStep(MonitorWriteStepConfig config)
    {
        Config.Steps.Add(config);
        AddStep(new MonitorWriteStepViewModel(this, config));
    }

    internal MonitorWritePointViewModel? FindPoint(MonitorWriteStepConfig config)
        => _page.FindMonitorPoint(config);

    #endregion
}
