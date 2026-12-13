using Avalonia.Controls;
using Avalonia.Input;

namespace DevicePoller.Services;

/// <summary>基于 TopLevel 剪贴板的实现（宿主就绪后生效）</summary>
public sealed class ClipboardService : IClipboardService
{
    private TopLevel? _host;

    /// <summary>宿主就绪后安装</summary>
    /// <param name="host">宿主顶层控件</param>
    public void Install(TopLevel host)
    {
        _host = host;
    }

    /// <inheritdoc/>
    public void SetText(string text)
    {
        if (_host?.Clipboard is not { } clipboard)
        {
            return;
        }

        var transfer = new DataTransfer();
        transfer.Add(DataTransferItem.CreateText(text));
        _ = clipboard.SetDataAsync(transfer);
    }
}

/// <summary>无宿主场景的空实现（测试或窗口未挂载时静默）</summary>
public sealed class NullClipboardService : IClipboardService
{
    /// <summary>全局唯一实例</summary>
    public static readonly NullClipboardService Instance = new();

    private NullClipboardService()
    {
    }

    /// <inheritdoc/>
    public void SetText(string text)
    {
    }
}