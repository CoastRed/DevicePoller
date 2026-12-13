using System.Collections.Specialized;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using DevicePoller.ViewModels.Serial;

namespace DevicePoller.Views.Serial;

/// <summary>串口调试页：负责日志列表自动滚动与历史发送回填</summary>
public partial class SerialDebugView : UserControl
{
    private SerialDebugViewModel? _viewModel;
    private SerialSessionViewModel? _hookedSession;

    public SerialDebugView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        DetachedFromVisualTree += OnDetachedFromVisualTree;
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        UnhookViewModel();
        _viewModel = DataContext as SerialDebugViewModel;
        if (_viewModel is null)
        {
            return;
        }

        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        HookSession(_viewModel.SelectedSession);
    }

    private void OnDetachedFromVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        UnhookViewModel();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SerialDebugViewModel.SelectedSession) && _viewModel is not null)
        {
            HookSession(_viewModel.SelectedSession);
        }
    }

    private void HookSession(SerialSessionViewModel? session)
    {
        if (_hookedSession is not null)
        {
            _hookedSession.FilteredLogEntries.CollectionChanged -= OnLogsCollectionChanged;
        }

        _hookedSession = session;
        if (_hookedSession is not null)
        {
            _hookedSession.FilteredLogEntries.CollectionChanged += OnLogsCollectionChanged;
        }
    }

    private void UnhookViewModel()
    {
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _viewModel = null;
        }

        HookSession(null);
    }

    private void OnLogsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action != NotifyCollectionChangedAction.Add || _hookedSession is null || _hookedSession.PauseAutoScroll)
        {
            return;
        }

        var count = _hookedSession.FilteredLogEntries.Count;
        if (count == 0)
        {
            return;
        }

        var lastItem = _hookedSession.FilteredLogEntries[count - 1];
        Dispatcher.UIThread.Post(() => SerialLogList.ScrollIntoView(lastItem), DispatcherPriority.Background);
    }

    private void OnHistorySelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is not ComboBox combo || combo.SelectedItem is not string text)
        {
            return;
        }

        _hookedSession?.SelectHistoryCommand.Execute(text);
        combo.SelectedItem = null;
    }
}