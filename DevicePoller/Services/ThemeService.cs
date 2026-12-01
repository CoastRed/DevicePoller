using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Platform;
using Avalonia.Styling;

namespace DevicePoller.Services;

/// <summary>主题切换服务：按名称应用自包含主题字典，支持跟随系统</summary>
public interface IThemeService
{
    /// <summary>可用主题名列表（按注册顺序，新主题自动进入配置页下拉框）</summary>
    IReadOnlyList<string> AvailableThemes { get; }

    /// <summary>按名称应用主题；System 表示跟随系统明暗，未知名回退 Light</summary>
    void Apply(string? name);
}

/// <summary>
/// 主题切换实现。
/// 新增主题三步：复制 Themes\Dark.axaml 为新文件并替换全部语义 key 值 → 注册表加一行 ThemeDefinition → 完成
/// </summary>
public sealed class ThemeService : IThemeService
{
    #region 字段与构造

    /// <summary>主题定义；IsDark 决定 Semi 原生控件的明暗变体</summary>
    private sealed record ThemeDefinition(string Name, Uri Source, bool IsDark);

    private static readonly Dictionary<string, ThemeDefinition> Themes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Light"] = new("Light", new Uri("avares://DevicePoller/Themes/Light.axaml"), IsDark: false),
        ["Dark"] = new("Dark", new Uri("avares://DevicePoller/Themes/Dark.axaml"), IsDark: true),
    };

    private const string SystemTheme = "System";
    private const string ThemeUriMarker = "/Themes/";
    private const string ThemeIdentifierKey = "__ThemeIdentifier";
    private const string FallbackTheme = "Light";

    private readonly object _gate = new();
    private bool _subscribed;
    private string _currentName = FallbackTheme;

    #endregion

    #region 主题应用

    /// <inheritdoc />
    public IReadOnlyList<string> AvailableThemes => [.. Themes.Keys, SystemTheme];

    /// <inheritdoc />
    public void Apply(string? name)
    {
        var app = Application.Current;
        if (app is null)
        {
            return;
        }

        lock (_gate)
        {
            _currentName = ResolveName(name);
            EnsurePlatformListener(app);
            if (_currentName == SystemTheme)
            {
                ApplySystemTheme(app);
            }
            else if (Themes.TryGetValue(_currentName, out var definition))
            {
                ApplyDefinition(app, definition);
            }
        }
    }

    #endregion

    #region 私有辅助

    private static string ResolveName(string? name)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Equals(SystemTheme, StringComparison.OrdinalIgnoreCase))
        {
            return SystemTheme;
        }

        return Themes.ContainsKey(trimmed) ? Themes[trimmed].Name : FallbackTheme;
    }

    private static void ApplyDefinition(Application app, ThemeDefinition definition)
    {
        app.RequestedThemeVariant = definition.IsDark ? ThemeVariant.Dark : ThemeVariant.Light;
        SwapThemeDictionary(app, definition);
    }

    /// <summary>跟随系统：按平台当前明暗选择 Light/Dark 主题字典</summary>
    private static void ApplySystemTheme(Application app)
    {
        var values = app.PlatformSettings?.GetColorValues();
        var isDark = values is { ThemeVariant: PlatformThemeVariant.Dark };
        ApplyDefinition(app, Themes[isDark ? "Dark" : "Light"]);
    }

    private static void SwapThemeDictionary(Application app, ThemeDefinition definition)
    {
        if (app.Resources is not ResourceDictionary resources)
        {
            return;
        }

        var dictionaries = resources.MergedDictionaries;
        var index = -1;
        for (var i = dictionaries.Count - 1; i >= 0; i--)
        {
            var isThemeEntry = dictionaries[i] switch
            {
                // XAML 声明的默认主题（有 Source）与运行时加载的主题（有标识 key）均可定位
                ResourceInclude include => include.Source?.ToString().Contains(ThemeUriMarker, StringComparison.OrdinalIgnoreCase) == true,
                ResourceDictionary dictionary => dictionary.ContainsKey(ThemeIdentifierKey),
                _ => false
            };
            if (isThemeEntry)
            {
                index = i;
                dictionaries.RemoveAt(i);
            }
        }

        var themeDictionary = (ResourceDictionary)AvaloniaXamlLoader.Load(definition.Source);
        if (index >= 0)
        {
            dictionaries.Insert(index, themeDictionary);
        }
        else
        {
            dictionaries.Add(themeDictionary);
        }
    }

    /// <summary>订阅平台明暗变化（仅首次）；事件内按当前模式决定是否响应</summary>
    private void EnsurePlatformListener(Application app)
    {
        if (_subscribed || app.PlatformSettings is not { } settings)
        {
            return;
        }

        settings.ColorValuesChanged += OnColorValuesChanged;
        _subscribed = true;
    }

    private void OnColorValuesChanged(object? sender, PlatformColorValues e)
    {
        if (Application.Current is not { } app)
        {
            return;
        }

        lock (_gate)
        {
            if (_currentName != SystemTheme)
            {
                return;
            }

            ApplySystemTheme(app);
        }
    }

    #endregion
}