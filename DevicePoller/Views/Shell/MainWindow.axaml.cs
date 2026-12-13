using System;
using Avalonia.Controls;

namespace DevicePoller.Views.Shell;

public partial class MainWindow : Window
{
    private int _dialogOverlayDepth;

    public MainWindow()
    {
        InitializeComponent();
    }

    /// <summary>显示主窗口模态蒙版（支持嵌套调用，释放后自动恢复）</summary>
    public IDisposable BeginDialogOverlay()
    {
        _dialogOverlayDepth++;
        DialogBackdrop.IsVisible = true;
        return new OverlayScope(this);
    }

    private void EndDialogOverlay()
    {
        if (_dialogOverlayDepth > 0)
        {
            _dialogOverlayDepth--;
        }

        DialogBackdrop.IsVisible = _dialogOverlayDepth > 0;
    }

    private sealed class OverlayScope(MainWindow owner) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            owner.EndDialogOverlay();
        }
    }
}