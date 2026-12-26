using Avalonia;
using Avalonia.Controls;

namespace DevicePoller.Behaviors;

/// <summary>把超限状态映射为控件的样式类：DataGrid 行会复用，只能经样式里的绑定随数据切换</summary>
public static class OverLimitBehavior
{
    public const string ClassName = "overLimit";

    public static readonly AttachedProperty<bool> IsOverLimitProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("IsOverLimit", typeof(OverLimitBehavior));

    static OverLimitBehavior()
    {
        IsOverLimitProperty.Changed.AddClassHandler<Control, bool>(
            static (control, args) => control.Classes.Set(ClassName, args.NewValue.GetValueOrDefault()));
    }

    public static bool GetIsOverLimit(Control control) => control.GetValue(IsOverLimitProperty);

    public static void SetIsOverLimit(Control control, bool value) => control.SetValue(IsOverLimitProperty, value);
}
