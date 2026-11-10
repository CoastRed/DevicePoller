using System;
using Avalonia.Markup.Xaml;

namespace DevicePoller.Localization;

/// <summary>XAML 本地化标记扩展：Text="{loc:L Key=Main_Connections}"</summary>
public sealed class LExtension : MarkupExtension
{
    public LExtension()
    {
    }

    public LExtension(string key)
    {
        Key = key;
    }

    /// <summary>资源键</summary>
    public string Key { get; set; } = string.Empty;

    public override object ProvideValue(IServiceProvider serviceProvider)
        => Strings.Get(Key);
}
