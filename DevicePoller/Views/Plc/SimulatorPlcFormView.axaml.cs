using Avalonia.Controls;
using DevicePoller.Core.Modbus;
using DevicePoller.Localization;
using DevicePoller.Services;
using DevicePoller.ViewModels.Plc;
using DevicePoller.Views.Mobile;

namespace DevicePoller.Views.Plc;

/// <summary>移动端新建虚拟 PLC 表单（DataContext 为 PlcSimulatorViewModel）：行内校验取自 ViewModel 暴露的错误属性，保存以 PLC 数量变化判定成功</summary>
public partial class SimulatorPlcFormView : UserControl
{
    #region 字段与构造

    /// <summary>限定哪些属性变更算"未保存修改"</summary>
    private static readonly HashSet<string> TrackedProperties =
    [
        nameof(PlcSimulatorViewModel.NewPlcName),
        nameof(PlcSimulatorViewModel.NewPlcTags),
        nameof(PlcSimulatorViewModel.SelectedTagSuggestion),
        nameof(PlcSimulatorViewModel.NewPlcProtocolDisplay),
        nameof(PlcSimulatorViewModel.NewPlcHost),
        nameof(PlcSimulatorViewModel.NewPlcPort),
        nameof(PlcSimulatorViewModel.NewPlcWordOrder),
        nameof(PlcSimulatorViewModel.NewPlcMaxUnitText),
    ];

    public SimulatorPlcFormView()
    {
        InitializeComponent();
        // 移动系统没有串口能力：协议只提供 TCP
        ProtocolPicker.ItemsSource = FormFactor.IsMobileOS
            ? [ModbusTransportDisplay.Tcp]
            : PlcSimulatorViewModel.ProtocolDisplayOptions;
    }

    #endregion

    #region 压栈入口

    /// <summary>以宿主 ViewModel 为 DataContext 全屏压入新建 PLC 表单；取消 / 放弃时恢复打开前的草稿</summary>
    public static Task PushAsync(Control source, PlcSimulatorViewModel viewModel)
    {
        var view = new SimulatorPlcFormView { DataContext = viewModel };
        var draft = SimulatorPlcDraft.Capture(viewModel);
        return MobileFormPage.PushAsync(
            source,
            LangStrings.Get("Mobile_NewPlc"),
            view,
            view.TrySaveAsync,
            () => viewModel.CanAddPlc,
            TrackedProperties,
            () => draft.Restore(viewModel));
    }

    // 保存后以 PLC 数量变化判定成功：增加则返回状态文案（弹栈并提示），否则把原因留在页内
    private Task<string?> TrySaveAsync()
    {
        if (DataContext is not PlcSimulatorViewModel viewModel)
        {
            return Task.FromResult<string?>(null);
        }

        ShowSaveError(null);
        var before = viewModel.Plcs.Count;
        viewModel.AddPlcCommand.Execute(null);
        if (viewModel.Plcs.Count > before)
        {
            return Task.FromResult<string?>(viewModel.AddPlcStatusText);
        }

        ShowSaveError(viewModel.AddPlcStatusText);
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

    /// <summary>新建 PLC 草稿快照：表单直接绑定宿主 ViewModel，取消 / 放弃时按快照恢复</summary>
    private sealed record SimulatorPlcDraft(
        string Name,
        string Tags,
        string ProtocolDisplay,
        string Host,
        string Port,
        RegisterWordOrder WordOrder,
        string MaxUnitText)
    {
        public static SimulatorPlcDraft Capture(PlcSimulatorViewModel viewModel)
            => new(
                viewModel.NewPlcName,
                viewModel.NewPlcTags,
                viewModel.NewPlcProtocolDisplay,
                viewModel.NewPlcHost,
                viewModel.NewPlcPort,
                viewModel.NewPlcWordOrder,
                viewModel.NewPlcMaxUnitText);

        public void Restore(PlcSimulatorViewModel viewModel)
        {
            viewModel.NewPlcName = Name;
            viewModel.NewPlcTags = Tags;
            viewModel.SelectedTagSuggestion = null;
            viewModel.NewPlcProtocolDisplay = ProtocolDisplay;
            viewModel.NewPlcHost = Host;
            viewModel.NewPlcPort = Port;
            viewModel.NewPlcWordOrder = WordOrder;
            viewModel.NewPlcMaxUnitText = MaxUnitText;
        }
    }

    #endregion
}