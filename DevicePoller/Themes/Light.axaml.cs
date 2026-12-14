using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace DevicePoller.Themes;

/// <summary>Light 主题字典（编译进程序集；主题切换时按类型直接实例化，Native AOT / 裁剪安全）</summary>
public partial class Light : ResourceDictionary
{
    public Light()
    {
        AvaloniaXamlLoader.Load(this);
    }
}
