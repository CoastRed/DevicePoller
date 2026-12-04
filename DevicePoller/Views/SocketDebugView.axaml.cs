using System.Collections.Specialized;
using System.ComponentModel;
using Avalonia.Controls;
using DevicePoller.ViewModels;

namespace DevicePoller.Views;

/// <summary>网络调试页：接收区日志自动滚动到底部</summary>
public partial class SocketDebugView : UserControl
{
    private SocketDebugViewModel? _viewModel;
    private SocketSessionViewModel? _hookedSession;

    public SocketDebugView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        DetachedFromVisualTree += OnDetachedFromVisualTree;
    }

    /// <summary>监听页面与选中会话变化，挂钩日志集合</summary>
    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _viewModel = null;
        }

        HookSession(null);

        if (DataContext is SocketDebugViewModel viewModel)
        {
            _viewModel = viewModel;
            viewModel.PropertyChanged += OnViewModelPropertyChanged;
            HookSession(viewModel.SelectedSession);
        }
    }

    /// <summary>页面从可视树移除时解除订阅</summary>
    private void OnDetachedFromVisualTree(object? sender, Avalonia.VisualTreeAttachmentEventArgs e)
    {
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _viewModel = null;
        }

        HookSession(null);
    }

    /// <summary>选中会话切换时重新挂钩日志集合</summary>
    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SocketDebugViewModel.SelectedSession) && _viewModel is not null)
        {
            HookSession(_viewModel.SelectedSession);
        }
    }

    /// <summary>挂钩会话日志集合（解除旧挂钩）</summary>
    private void HookSession(SocketSessionViewModel? session)
    {
        if (_hookedSession is not null)
        {
            _hookedSession.LogEntries.CollectionChanged -= OnLogCollectionChanged;
        }

        _hookedSession = session;
        if (_hookedSession is not null)
        {
            _hookedSession.LogEntries.CollectionChanged += OnLogCollectionChanged;
        }
    }

    /// <summary>日志变化时自动滚动到底部</summary>
    private void OnLogCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_hookedSession is { LogEntries.Count: > 0 })
        {
            LogList.ScrollIntoView(_hookedSession.LogEntries[^1]);
        }
    }
}