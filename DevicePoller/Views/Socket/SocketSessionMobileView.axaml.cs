using System.Collections.Specialized;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Localization;
using DevicePoller.ViewModels.Socket;
using DevicePoller.Views.Mobile;

namespace DevicePoller.Views.Socket;

/// <summary>移动端网络调试收发页：顶部操作行（启停 / 清空 / 菜单：导出日志、实时落盘、删除快捷指令）+ 快捷指令芯片区 + 日志自动滚动 + 文本 / 十六进制输入发送</summary>
public partial class SocketSessionMobileView : UserControl
{
    #region 字段与构造

    private INotifyCollectionChanged? _observedLog;
    private bool _isDeleteMode;
    private readonly IRelayCommand _enterDeleteModeCommand;

    public SocketSessionMobileView()
    {
        InitializeComponent();
        _enterDeleteModeCommand = new RelayCommand(() => SetDeleteMode(true));
        DataContextChanged += (_, _) => ObserveLog();
    }

    #endregion

    #region 生命周期

    protected override void OnDetachedFromVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        if (_observedLog is not null)
        {
            _observedLog.CollectionChanged -= OnLogChanged;
            _observedLog = null;
        }

        base.OnDetachedFromVisualTree(e);
    }

    #endregion

    #region 日志滚动

    private void ObserveLog()
    {
        if (_observedLog is not null)
        {
            _observedLog.CollectionChanged -= OnLogChanged;
        }

        _observedLog = (DataContext as SocketSessionViewModel)?.FilteredLogEntries;
        if (_observedLog is not null)
        {
            _observedLog.CollectionChanged += OnLogChanged;
        }
    }

    private void OnLogChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (DataContext is SocketSessionViewModel { PauseAutoScroll: true })
        {
            return;
        }

        if (LogList.ItemCount > 0)
        {
            Dispatcher.UIThread.Post(() => LogList.ScrollIntoView(LogList.ItemCount - 1), DispatcherPriority.Background);
        }
    }

    #endregion

    #region 菜单

    // 命令以强类型从视图 DataContext 取；实时落盘文案随当前状态切换
    private void OnMoreClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control anchor || DataContext is not SocketSessionViewModel viewModel)
        {
            return;
        }

        var hasQuickCommands = viewModel.Scripts.Any(static script => !script.IsAutomated);
        // 发送中把"发文件"换成"取消发送"，避免重复发起
        var fileSendItem = viewModel.IsSendingFile
            ? new MobileMenuItem(LangStrings.Get("Serial_CancelFileSend"), viewModel.CancelSendFileCommand)
            : new MobileMenuItem(LangStrings.Get("Serial_SendFile"), viewModel.SendFileCommand, IsEnabled: viewModel.IsRunning);
        MobilePage.ShowCardMenu(
            anchor,
            new MobileMenuItem(LangStrings.Get("Mobile_ExportLog"), viewModel.ExportLogCommand),
            fileSendItem,
            new MobileMenuItem(
                LangStrings.Get(viewModel.IsFileLogging ? "Serial_FileLoggingStop" : "Serial_FileLoggingStart"),
                viewModel.ToggleFileLoggingCommand),
            new MobileMenuItem(LangStrings.Get("Mobile_DeleteQuickCommand"), _enterDeleteModeCommand, IsEnabled: hasQuickCommands, IsDangerous: true));
    }

    #endregion

    #region 快捷指令

    private async void OnQuickChipClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: SocketScriptItemViewModel script } || DataContext is not SocketSessionViewModel viewModel)
        {
            return;
        }

        if (_isDeleteMode)
        {
            // 删除走 ViewModel 既有的确认框；删完没有快捷指令时自动退出删除态
            await viewModel.DeleteScriptCommand.ExecuteAsync(script);
            if (!viewModel.Scripts.Any(static item => !item.IsAutomated))
            {
                SetDeleteMode(false);
            }

            return;
        }

        await viewModel.SendScriptCommand.ExecuteAsync(script);
    }

    private async void OnNewQuickClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SocketSessionViewModel viewModel)
        {
            await QuickCommandFormView.PushAsync(this, viewModel);
        }
    }

    private void OnDeleteModeDoneClicked(object? sender, RoutedEventArgs e) => SetDeleteMode(false);

    // 删除态只影响芯片区样式（红 ✕、新建换成完成），不引入 ViewModel 状态
    private void SetDeleteMode(bool enabled)
    {
        _isDeleteMode = enabled;
        QuickChipPanel.Classes.Set("deleteMode", enabled);
    }

    #endregion
}