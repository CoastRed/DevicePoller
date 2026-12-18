using System.Globalization;
using Avalonia.Controls;
using DevicePoller.Core.Modbus;
using DevicePoller.Localization;
using DevicePoller.ViewModels.Plc;
using DevicePoller.Views.Mobile;

namespace DevicePoller.Views.Plc;

/// <summary>移动端添加点位表单（DataContext 为 PlcSimulatorViewModel）：目标 PLC 锁定为当前 PLC，保存以 PointStatusText 是否为空判定成功</summary>
public partial class SimulatorPointFormView : UserControl
{
    #region 字段与构造

    /// <summary>限定哪些属性变更算"未保存修改"</summary>
    private static readonly HashSet<string> TrackedProperties =
    [
        nameof(PlcSimulatorViewModel.PointTargetPlc),
        nameof(PlcSimulatorViewModel.PointSlaveIdText),
        nameof(PlcSimulatorViewModel.PointAreaIndex),
        nameof(PlcSimulatorViewModel.PointDataType),
        nameof(PlcSimulatorViewModel.PointNameText),
        nameof(PlcSimulatorViewModel.PointStartText),
        nameof(PlcSimulatorViewModel.PointCountText),
    ];

    public SimulatorPointFormView()
    {
        InitializeComponent();
    }

    #endregion

    #region 压栈入口

    /// <summary>锁定目标 PLC 为当前 PLC 后全屏压入添加点位表单；取消 / 放弃时恢复打开前的草稿</summary>
    public static Task PushAsync(Control source, VirtualPlcViewModel plc)
    {
        var viewModel = plc.Page;
        viewModel.PointTargetPlc = plc;
        var view = new SimulatorPointFormView { DataContext = viewModel };
        var draft = SimulatorPointDraft.Capture(viewModel);
        return MobileFormPage.PushAsync(
            source,
            LangStrings.Get("Mobile_AddSimPoint"),
            view,
            view.TrySaveAsync,
            () => viewModel.CanAddPoints,
            TrackedProperties,
            () => draft.Restore(viewModel));
    }

    // 保存后以状态文案判定成功（成功时 ViewModel 不留状态）：成功返回新增数量文案（弹栈并提示），否则把原因留在页内
    private Task<string?> TrySaveAsync()
    {
        if (DataContext is not PlcSimulatorViewModel viewModel)
        {
            return Task.FromResult<string?>(null);
        }

        ShowSaveError(null);
        var count = int.Parse(viewModel.PointCountText.Trim(), CultureInfo.InvariantCulture);
        viewModel.AddPointsToPlcCommand.Execute(null);
        if (viewModel.PointStatusText is null)
        {
            return Task.FromResult<string?>(LangStrings.Format("Poll_PointsAdded", count, 0));
        }

        ShowSaveError(viewModel.PointStatusText);
        return Task.FromResult<string?>(null);
    }

    #endregion

    #region 私有辅助

    private void ShowSaveError(string? message)
    {
        var hasError = !string.IsNullOrWhiteSpace(message);
        SaveErrorBox.IsVisible = hasError;
        SaveErrorText.Text = hasError ? message : null;
    }

    #endregion

    #region 草稿快照

    /// <summary>添加点位草稿快照：表单直接绑定宿主 ViewModel，取消 / 放弃时按快照恢复</summary>
    private sealed record SimulatorPointDraft(
        VirtualPlcViewModel? Target,
        string SlaveIdText,
        int AreaIndex,
        RegisterDataType DataType,
        string NameText,
        string StartText,
        string CountText)
    {
        public static SimulatorPointDraft Capture(PlcSimulatorViewModel viewModel)
            => new(
                viewModel.PointTargetPlc,
                viewModel.PointSlaveIdText,
                viewModel.PointAreaIndex,
                viewModel.PointDataType,
                viewModel.PointNameText,
                viewModel.PointStartText,
                viewModel.PointCountText);

        public void Restore(PlcSimulatorViewModel viewModel)
        {
            viewModel.PointSlaveIdText = SlaveIdText;
            viewModel.PointAreaIndex = AreaIndex;
            viewModel.PointDataType = DataType;
            viewModel.PointNameText = NameText;
            viewModel.PointStartText = StartText;
            viewModel.PointCountText = CountText;
            viewModel.PointTargetPlc = Target;
        }
    }

    #endregion
}