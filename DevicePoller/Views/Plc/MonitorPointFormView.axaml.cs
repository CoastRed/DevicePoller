using Avalonia;
using Avalonia.Controls;
using DevicePoller.Core.Modbus;
using DevicePoller.Localization;
using DevicePoller.ViewModels.Plc;
using DevicePoller.Views.Mobile;

namespace DevicePoller.Views.Plc;

/// <summary>移动端新增点位表单（DataContext 为 PlcMonitorViewModel）：行内校验取自 ViewModel 暴露的错误属性，保存以点位总数变化判定成功</summary>
public partial class MonitorPointFormView : UserControl
{
    #region 字段与属性

    /// <summary>限定哪些属性变更算"未保存修改"（宿主 ViewModel 的状态文案变化不算）</summary>
    private static readonly HashSet<string> TrackedProperties =
    [
        nameof(PlcMonitorViewModel.SelectedSourceConnection),
        nameof(PlcMonitorViewModel.NewPointFunctionCode),
        nameof(PlcMonitorViewModel.NewPointSlaveId),
        nameof(PlcMonitorViewModel.NewPointAddress),
        nameof(PlcMonitorViewModel.NewPointCount),
        nameof(PlcMonitorViewModel.NewPointDataType),
        nameof(PlcMonitorViewModel.NewPointName),
        nameof(PlcMonitorViewModel.NewPointTags),
        nameof(PlcMonitorViewModel.SelectedTagSuggestion),
        nameof(PlcMonitorViewModel.NewPointScale),
        nameof(PlcMonitorViewModel.NewPointOffset),
        nameof(PlcMonitorViewModel.NewPointUnit),
        nameof(PlcMonitorViewModel.NewPointDecimals),
        nameof(PlcMonitorViewModel.NewPointBitIndex),
        nameof(PlcMonitorViewModel.NewPointEnumMap),
    ];

    /// <summary>源连接是否锁定：从分组页进入时隐藏选择器、只显示分组名</summary>
    public static readonly StyledProperty<bool> IsSourceLockedProperty =
        AvaloniaProperty.Register<MonitorPointFormView, bool>(nameof(IsSourceLocked));

    public MonitorPointFormView()
    {
        InitializeComponent();
    }

    /// <summary>源连接是否锁定</summary>
    public bool IsSourceLocked
    {
        get => GetValue(IsSourceLockedProperty);
        set => SetValue(IsSourceLockedProperty, value);
    }

    #endregion

    #region 压栈入口

    /// <summary>以宿主 ViewModel 为 DataContext 全屏压入新增点位表单；lockSource 为 true 时隐藏连接选择器；取消 / 放弃时恢复打开前的草稿</summary>
    public static Task PushAsync(Control source, PlcMonitorViewModel viewModel, bool lockSource)
    {
        var view = new MonitorPointFormView { DataContext = viewModel, IsSourceLocked = lockSource };
        var draft = MonitorPointDraft.Capture(viewModel);
        return MobileFormPage.PushAsync(
            source,
            LangStrings.Get("Mobile_AddPoint"),
            view,
            view.TrySaveAsync,
            () => viewModel.CanSubmitNewPoint && !viewModel.IsAnyRunning,
            TrackedProperties,
            () => draft.Restore(viewModel));
    }

    // 保存后以点位总数变化判定成功：增加则返回状态文案（弹栈并提示），否则把原因留在页内
    private Task<string?> TrySaveAsync()
    {
        if (DataContext is not PlcMonitorViewModel viewModel)
        {
            return Task.FromResult<string?>(null);
        }

        ShowSaveError(null);
        var before = viewModel.Groups.Sum(g => g.Points.Count);
        viewModel.AddPointCommand.Execute(null);
        var after = viewModel.Groups.Sum(g => g.Points.Count);
        if (after > before)
        {
            return Task.FromResult<string?>(viewModel.AddPointStatusText);
        }

        ShowSaveError(viewModel.AddPointStatusText);
        return Task.FromResult<string?>(null);
    }

    #endregion

    #region 私有辅助

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsSourceLockedProperty)
        {
            SourcePicker.IsVisible = !IsSourceLocked;
            LockedSourceChip.IsVisible = IsSourceLocked;
        }
    }

    private void ShowSaveError(string? message)
    {
        var hasError = !string.IsNullOrWhiteSpace(message);
        SaveErrorBox.IsVisible = hasError;
        SaveErrorText.Text = hasError ? message : null;
    }

    #endregion

    #region 草稿快照

    /// <summary>新增点位草稿快照：表单直接绑定宿主 ViewModel，取消 / 放弃时按快照恢复</summary>
    private sealed record MonitorPointDraft(
        ConnectionViewModel? Connection,
        ModbusFunctionCode FunctionCode,
        string SlaveId,
        string Address,
        string Count,
        RegisterDataType DataType,
        string Name,
        string Tags,
        string Scale,
        string Offset,
        string Unit,
        string Decimals,
        string BitIndex,
        string EnumMap)
    {
        public static MonitorPointDraft Capture(PlcMonitorViewModel viewModel)
            => new(
                viewModel.SelectedSourceConnection,
                viewModel.NewPointFunctionCode,
                viewModel.NewPointSlaveId,
                viewModel.NewPointAddress,
                viewModel.NewPointCount,
                viewModel.NewPointDataType,
                viewModel.NewPointName,
                viewModel.NewPointTags,
                viewModel.NewPointScale,
                viewModel.NewPointOffset,
                viewModel.NewPointUnit,
                viewModel.NewPointDecimals,
                viewModel.NewPointBitIndex,
                viewModel.NewPointEnumMap);

        public void Restore(PlcMonitorViewModel viewModel)
        {
            viewModel.SelectedSourceConnection = Connection;
            viewModel.NewPointFunctionCode = FunctionCode;
            viewModel.NewPointDataType = DataType;
            viewModel.NewPointSlaveId = SlaveId;
            viewModel.NewPointAddress = Address;
            viewModel.NewPointCount = Count;
            viewModel.NewPointName = Name;
            viewModel.NewPointTags = Tags;
            viewModel.SelectedTagSuggestion = null;
            viewModel.NewPointScale = Scale;
            viewModel.NewPointOffset = Offset;
            viewModel.NewPointUnit = Unit;
            viewModel.NewPointDecimals = Decimals;
            viewModel.NewPointBitIndex = BitIndex;
            viewModel.NewPointEnumMap = EnumMap;
        }
    }

    #endregion
}