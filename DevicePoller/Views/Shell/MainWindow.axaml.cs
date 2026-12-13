using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace DevicePoller.Views.Shell;

public partial class MainWindow : Window
{
    private int _dialogOverlayDepth;

    public MainWindow()
    {
        InitializeComponent();
        PropertyChanged += (_, e) =>
        {
            if (e.Property == WindowStateProperty)
            {
                UpdateMaximizeGlyph();
            }
        };
        UpdateMaximizeGlyph();
    }

    /// <summary>显示工作区模态蒙版并禁用其交互（标题栏保持可拖动）；支持嵌套调用，释放后自动恢复</summary>
    public IDisposable BeginDialogOverlay()
    {
        _dialogOverlayDepth++;
        ShellView.IsEnabled = false;
        DialogBackdrop.IsVisible = true;
        return new OverlayScope(this);
    }

    private void EndDialogOverlay()
    {
        if (_dialogOverlayDepth > 0)
        {
            _dialogOverlayDepth--;
        }

        var isOverlayActive = _dialogOverlayDepth > 0;
        DialogBackdrop.IsVisible = isOverlayActive;
        ShellView.IsEnabled = !isOverlayActive;
    }

    /// <summary>标题栏拖动与双击最大化（系统非客户区命中测试未接管时的兜底实现）</summary>
    private void OnTitleBarPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Handled || e.Source is Button || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        if (e.ClickCount == 2)
        {
            ToggleMaximized();
            return;
        }

        BeginMoveDrag(e);
    }

    private void OnMinimizeButtonClick(object? sender, RoutedEventArgs e)
        => WindowState = WindowState.Minimized;

    private void OnMaximizeButtonClick(object? sender, RoutedEventArgs e)
        => ToggleMaximized();

    private void OnCloseButtonClick(object? sender, RoutedEventArgs e)
        => Close();

    private void ToggleMaximized()
        => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void UpdateMaximizeGlyph()
    {
        var isMaximized = WindowState == WindowState.Maximized;
        MaximizeGlyph.IsVisible = !isMaximized;
        RestoreGlyph.IsVisible = isMaximized;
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
