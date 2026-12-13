using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Localization;

namespace DevicePoller.ViewModels.Base;

#region 一键写入脚本基类

/// <summary>一键写入脚本基类：步骤集合管理与序号刷新，名称与执行引擎由页面派生类实现</summary>
public abstract class WriteScriptViewModelBase : LocalizationAwareViewModelBase
{
    /// <summary>步骤数量文案的资源键</summary>
    protected abstract string StepCountKey { get; }

    protected WriteScriptViewModelBase()
    {
        ExecuteCommand = new AsyncRelayCommand(ExecuteCore);
    }

    /// <summary>写入步骤；列表顺序即执行顺序</summary>
    public ObservableCollection<WriteStepViewModelBase> Steps { get; } = [];

    /// <summary>执行脚本命令</summary>
    public IAsyncRelayCommand ExecuteCommand { get; }

    /// <summary>步骤数量展示</summary>
    public string StepCountDisplay => LangStrings.Format(StepCountKey, Steps.Count);

    /// <summary>是否已有写入步骤（供空状态展示）</summary>
    public bool HasSteps => Steps.Count > 0;

    /// <summary>执行脚本（派生类实现页面写入引擎）</summary>
    protected abstract Task ExecuteCore();

    /// <summary>语言热切换后刷新步骤计数与步骤内持久展示文案</summary>
    protected override void OnCultureChangedCore() => RefreshSteps();

    /// <summary>名称变更写回工程配置</summary>
    protected abstract void OnNameChangedCore(string value);

    /// <summary>步骤在工程配置步骤列表中的位置重排</summary>
    protected abstract void MoveStepCore(int index, int target);

    /// <summary>从工程配置移除步骤</summary>
    protected abstract void RemoveStepCore(WriteStepViewModelBase step);

    /// <summary>添加步骤并刷新序号（调用方负责先写入工程配置）</summary>
    protected void AddStep(WriteStepViewModelBase step)
    {
        Steps.Add(step);
        RefreshSteps();
    }

    /// <summary>上/下移动步骤（越界忽略），同步重排配置并刷新序号</summary>
    internal void MoveStep(WriteStepViewModelBase step, int offset)
    {
        var index = Steps.IndexOf(step);
        var target = index + offset;
        if (index < 0 || target < 0 || target >= Steps.Count)
        {
            return;
        }

        Steps.Move(index, target);
        MoveStepCore(index, target);
        RefreshSteps();
    }

    /// <summary>移除步骤并同步配置与序号</summary>
    internal void RemoveStep(WriteStepViewModelBase step)
    {
        if (Steps.Remove(step))
        {
            RemoveStepCore(step);
            RefreshSteps();
        }
    }

    /// <summary>刷新全部步骤序号与计数展示</summary>
    internal void RefreshSteps()
    {
        for (var i = 0; i < Steps.Count; i++)
        {
            Steps[i].Refresh(i, Steps.Count - 1);
        }

        OnPropertyChanged(nameof(StepCountDisplay));
        OnPropertyChanged(nameof(HasSteps));
    }
}

#endregion

/// <summary>一键写入步骤基类：序号与可达性、移动/删除命令与点位失效展示</summary>
public abstract class WriteStepViewModelBase : ViewModelBase
{
    private readonly WriteScriptViewModelBase _owner;

    protected WriteStepViewModelBase(WriteScriptViewModelBase owner)
    {
        _owner = owner;
        MoveUpCommand = new RelayCommand(() => _owner.MoveStep(this, -1));
        MoveDownCommand = new RelayCommand(() => _owner.MoveStep(this, 1));
        RemoveCommand = new RelayCommand(() => _owner.RemoveStep(this));
    }

    /// <summary>执行顺序，从 1 开始</summary>
    public int Sequence { get; private set; }

    /// <summary>是否可上移</summary>
    public bool CanMoveUp { get; private set; }

    /// <summary>是否可下移</summary>
    public bool CanMoveDown { get; private set; }

    /// <summary>点位名称展示；引用失效时显示缺失提示</summary>
    public string PointNameDisplay { get; private set; } = string.Empty;

    /// <summary>点位是否已不存在</summary>
    public bool IsPointMissing { get; private set; } = true;

    /// <summary>上移命令</summary>
    public RelayCommand MoveUpCommand { get; }

    /// <summary>下移命令</summary>
    public RelayCommand MoveDownCommand { get; }

    /// <summary>删除步骤命令</summary>
    public RelayCommand RemoveCommand { get; }

    /// <summary>值文本变更写回工程配置</summary>
    protected abstract void OnValueChangedCore(string value);

    /// <summary>解析步骤引用的点位名称；null 表示点位已不存在</summary>
    protected abstract string? ResolvePointName();

    /// <summary>点位缺失时的展示文案</summary>
    protected abstract string MissingPointText { get; }

    /// <summary>刷新序号、可达性与点位失效状态（由脚本在集合变化后调用）</summary>
    internal void Refresh(int index, int lastIndex)
    {
        Sequence = index + 1;
        CanMoveUp = index > 0;
        CanMoveDown = index < lastIndex;
        var name = ResolvePointName();
        IsPointMissing = name is null;
        PointNameDisplay = name ?? MissingPointText;
        OnPropertyChanged(string.Empty);
    }
}