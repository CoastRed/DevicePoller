using Avalonia;
using Avalonia.Controls;
using DevicePoller.Core.Messaging;

namespace DevicePoller.Behaviors;

/// <summary>十六进制输入框实时格式化：清洗分隔符并每两位插入空格，按逻辑位置保持光标</summary>
public static class HexInputBehavior
{
    /// <summary>是否启用实时格式化（可绑定）</summary>
    public static readonly AttachedProperty<bool> IsEnabledProperty =
        AvaloniaProperty.RegisterAttached<TextBox, bool>("IsEnabled", typeof(HexInputBehavior));

    private static bool _formatting;

    static HexInputBehavior()
    {
        IsEnabledProperty.Changed.AddClassHandler<TextBox, bool>(OnIsEnabledChanged);
    }

    /// <summary>读取启用状态</summary>
    public static bool GetIsEnabled(TextBox box) => box.GetValue(IsEnabledProperty);

    /// <summary>设置启用状态</summary>
    public static void SetIsEnabled(TextBox box, bool value) => box.SetValue(IsEnabledProperty, value);

    /// <summary>启用状态变化时挂接或移除文本变化监听</summary>
    private static void OnIsEnabledChanged(TextBox box, AvaloniaPropertyChangedEventArgs<bool> args)
    {
        if (GetIsEnabled(box))
        {
            box.TextChanged += OnTextChanged;
            Format(box);
        }
        else
        {
            box.TextChanged -= OnTextChanged;
        }
    }

    /// <summary>文本变化时格式化（防重入）</summary>
    private static void OnTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (_formatting || sender is not TextBox box)
        {
            return;
        }

        Format(box);
    }

    /// <summary>执行格式化并按逻辑位置恢复光标</summary>
    private static void Format(TextBox box)
    {
        var text = box.Text ?? string.Empty;
        var formatted = MessageDataEncoder.FormatHexText(text);
        if (formatted == text)
        {
            return;
        }

        var logical = CountHexCharsBefore(text, box.CaretIndex);
        _formatting = true;
        try
        {
            box.Text = formatted;
            box.CaretIndex = ToCaretIndex(formatted, logical);
        }
        finally
        {
            _formatting = false;
        }
    }

    /// <summary>统计光标前的有效十六进制字符数（基于格式化前的文本）</summary>
    public static int CountHexCharsBefore(string text, int caretIndex)
    {
        var count = 0;
        var end = Math.Min(caretIndex, text.Length);
        for (var i = 0; i < end; i++)
        {
            if (Uri.IsHexDigit(text[i]))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>把逻辑字符位置映射为格式化文本中的光标位置</summary>
    public static int ToCaretIndex(string formatted, int logicalCount)
    {
        var seen = 0;
        for (var i = 0; i < formatted.Length; i++)
        {
            if (!Uri.IsHexDigit(formatted[i]))
            {
                continue;
            }

            if (seen == logicalCount)
            {
                return i;
            }

            seen++;
        }

        return formatted.Length;
    }
}