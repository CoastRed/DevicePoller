using System.Collections.Specialized;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;
using DevicePoller.Localization;
using DevicePoller.Services;
using DevicePoller.ViewModels.Socket;
using DevicePoller.Views.Dialogs;
using DevicePoller.Views.Mobile;

namespace DevicePoller.Views.Socket;

/// <summary>移动端网络调试收发页：顶部操作行（启停 / 清空 / 菜单：导出日志、发文件、实时落盘）+ 快捷指令下拉发送 + 日志自动滚动 + 发送栏（TCP 服务端目标客户端 / 可撑高的输入框 / "选项"模态框配置模式、编码、清除输入、校验、结束符、尾串）</summary>
public partial class SocketSessionMobileView : UserControl
{
    #region 字段与构造

    private INotifyCollectionChanged? _observedLog;

    public SocketSessionMobileView()
    {
        InitializeComponent();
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

    #region 日志滚动与复制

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

    // 命令以强类型从视图 DataContext 取，避免反射式跨层绑定
    private void OnCopyLogClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { Tag: SocketLogEntry entry } && DataContext is SocketSessionViewModel viewModel)
        {
            viewModel.CopyLogEntryCommand.Execute(entry);
        }
    }

    #endregion

    #region 菜单与选项对话框

    private void OnMoreClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control anchor || DataContext is not SocketSessionViewModel viewModel)
        {
            return;
        }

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
                viewModel.ToggleFileLoggingCommand));
    }

    // 快捷指令菜单：新建 / 编辑走全屏表单页，删除带确认框；编辑与删除针对下拉框当前选中项
    private void OnQuickMenuClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control anchor || DataContext is not SocketSessionViewModel viewModel)
        {
            return;
        }

        var selected = viewModel.SelectedQuickCommand;
        MobilePage.ShowCardMenu(
            anchor,
            new MobileMenuItem(LangStrings.Get("Script_AddQuick"), new AsyncRelayCommand(() => QuickCommandFormView.PushAsync(this, viewModel))),
            new MobileMenuItem(
                LangStrings.Get("Mobile_EditQuickCommand"),
                new AsyncRelayCommand(() => QuickCommandFormView.PushAsync(this, viewModel, selected)),
                IsEnabled: selected is not null),
            new MobileMenuItem(
                LangStrings.Get("Mobile_DeleteQuickCommand"),
                viewModel.ConfirmDeleteQuickCommandCommand,
                Parameter: selected,
                IsEnabled: selected is not null,
                IsDangerous: true));
    }

    // 选项对话框：内容直接绑定会话属性、改动即时生效，没有"未保存修改"，关闭不触发放弃确认；无主视图覆盖层时（设计器 / 单元测试）忽略
    private async void OnOptionsClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not SocketSessionViewModel viewModel || DialogHost.Current is not { } host)
        {
            return;
        }

        // 底栏取消按钮隐藏，但取消命令仍指向关闭：右上角 ✕ 与系统返回键经取消命令关闭
        var closeCommand = new RelayCommand(host.Close);
        var sheet = new DialogSheet
        {
            Title = LangStrings.Get("Mobile_Options"),
            // 空的跟踪集合：任何属性变更都不算未保存修改（先于 Body 设置，绑定初始化回写也不计入）
            TrackedProperties = new HashSet<string>(),
            Body = new SocketSendOptionsView { DataContext = viewModel },
            PrimaryCommand = closeCommand,
            CancelCommand = closeCommand,
            IsCancelVisible = false,
        };
        await host.ShowAsync(sheet);
    }

    #endregion
}