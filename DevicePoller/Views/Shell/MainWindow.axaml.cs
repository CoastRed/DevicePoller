using System;
using System.Runtime.InteropServices;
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
        // macOS 使用系统原生红绿灯（左上角）：改回完整窗口装饰并扩展客户区，自绘按钮与左侧标题由 macos 样式类隐藏
        if (OperatingSystem.IsMacOS())
        {
            WindowDecorations = WindowDecorations.Full;
            Classes.Set("macos", true);
        }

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

    /// <summary>窗口打开后向 DWM 声明圆角偏好：BorderOnly 自绘标题栏的窗口不会被系统自动圆角，Windows 11 由 DWM 裁切四角（最大化时自动恢复直角）</summary>
    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        ApplyRoundedCorners();
    }

    // 仅 Windows 11 及以上支持 DWM 圆角；其它平台保持系统默认（macOS 自带圆角，Linux 由窗口管理器决定）
    private void ApplyRoundedCorners()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) || TryGetPlatformHandle()?.Handle is not { } handle)
        {
            return;
        }

        const int dwmwaWindowCornerPreference = 33;
        var preference = 2; // DWMWCP_ROUND：Windows 11 标准圆角（约 8 px）
        _ = DwmSetWindowAttribute(handle, dwmwaWindowCornerPreference, ref preference, sizeof(int));
    }

    // 返回 HRESULT；旧版 Windows 不支持该属性时返回错误码，忽略即可
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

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
