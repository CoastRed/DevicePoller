using System.Text.RegularExpressions;
using Xunit;

namespace DevicePoller.Core.Tests.Styles;

/// <summary>
/// 样式作用域守卫（AGENTS.md 七）：
/// 1. 全局样式文件（App.axaml 引入）之间不得重复定义同一选择器
/// 2. 作用域文件（视图本地样式、未被 App.axaml 引入的 StyleInclude）不得完整复制或原样冗余全局定义
/// 3. 两个作用域文件不得定义选择器与内容都完全相同的样式，这类样式应提升到全局
/// </summary>
public sealed class StyleDuplicationGuardTests
{
    private static readonly string RepoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
    private static readonly string AppRoot = Path.Combine(RepoRoot, "DevicePoller");

    [Fact]
    public void 全局样式文件之间不得重复定义同一选择器()
    {
        var offenders = LoadGlobal()
            .SelectMany(file => file.Styles.Select(style => (file.Path, style.Selector)))
            .GroupBy(item => item.Selector, StringComparer.Ordinal)
            .Where(group => group.Select(item => item.Path).Distinct().Count() > 1)
            .Select(group => $"{group.Key}: {string.Join(", ", group.Select(item => Path.GetFileName(item.Path)).Distinct())}")
            .ToList();

        Assert.True(offenders.Count == 0, "全局样式重复定义：" + Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    [Fact]
    public void 作用域样式不得完整复制或原样冗余全局样式()
    {
        var shared = LoadGlobal()
            .SelectMany(file => file.Styles)
            .GroupBy(style => style.Selector, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First().Setters, StringComparer.Ordinal);

        var offenders = new List<string>();
        foreach (var file in LoadScoped())
        {
            foreach (var style in file.Styles)
            {
                if (!shared.TryGetValue(style.Selector, out var reference))
                {
                    continue;
                }

                if (reference.IsSubsetOf(style.Setters))
                {
                    offenders.Add($"{Rel(file.Path)}: {style.Selector} 完整复制了全局定义");
                }
                else if (style.Setters.IsSubsetOf(reference))
                {
                    offenders.Add($"{Rel(file.Path)}: {style.Selector} 的 Setter 与全局定义完全相同，应删除本地副本");
                }
            }
        }

        Assert.True(offenders.Count == 0, "作用域样式与全局样式重复：" + Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    [Fact]
    public void 两个作用域文件不得定义内容完全相同的样式()
    {
        var offenders = LoadScoped()
            .SelectMany(file => file.Styles.Select(style => (file.Path, style.Selector, Key: style.Selector + "|" + string.Join(";", style.Setters.OrderBy(x => x, StringComparer.Ordinal)))))
            .Where(item => !ScopedDuplicateAllowList.ContainsKey(item.Selector))
            .GroupBy(item => item.Key, StringComparer.Ordinal)
            .Where(group => group.Select(item => item.Path).Distinct().Count() > 1)
            .Select(group => $"{group.First().Selector}: {string.Join(", ", group.Select(item => Rel(item.Path)))}")
            .ToList();

        Assert.True(offenders.Count == 0, "同一选择器在多个作用域文件中定义且内容相同，应提升到全局：" + Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    // 允许在多个作用域文件中保留相同副本的选择器及原因；新增条目须写明为何不能提升到全局
    private static readonly Dictionary<string, string> ScopedDuplicateAllowList = new(StringComparer.Ordinal)
    {
        ["Button.primaryAction"] = "PLC 三页主按钮的 40 / 110 大尺寸；提升为全局会改变对话框与设置页按钮高度，待统一按钮尺寸规范时处理",
        ["Border.connectionSidebar"] = "容器查询内的响应式宽度覆盖（PlcClientView / SocketDebugView），只能留在视图",
        ["ListBox.connectionList > ListBoxItem:selected Border.groupChip"] = "基础类 Border.groupChip 在 PLC 页与调试页不同，后代样式须与基础类同作用域",
        ["Button.sidebarAction:pointerover"] = "基础类 Button.sidebarAction 在 PLC 页与调试页不同，伪类样式须与基础类同作用域",
        ["RadioButton.configTab:pointerover"] = "基础类 RadioButton.configTab 在模拟器页与调试页不同，伪类样式须与基础类同作用域",
        ["RadioButton.configTab:pressed"] = "同上",
        ["RadioButton.configTab:checked"] = "同上",
        ["RadioButton.configTab:checked:pointerover"] = "同上",
    };

    private static string Rel(string path) => Path.GetRelativePath(RepoRoot, path);

    // 全局：App.axaml 以 StyleInclude 引入的 Styles/*.axaml
    private static List<(string Path, List<(string Selector, HashSet<string> Setters)> Styles)> LoadGlobal()
    {
        var app = File.ReadAllText(Path.Combine(AppRoot, "App.axaml"));
        var sources = Regex.Matches(app, "StyleInclude Source=\"avares://DevicePoller\\.App/Styles/([^\"]+)\"")
            .Select(match => Path.Combine(AppRoot, "Styles", match.Groups[1].Value))
            .ToList();
        Assert.NotEmpty(sources);
        return sources.Select(path => Parse(path, File.ReadAllText(path))).ToList();
    }

    // 作用域：Views 下全部 axaml + Styles 下未被 App.axaml 引入的文件
    private static List<(string Path, List<(string Selector, HashSet<string> Setters)> Styles)> LoadScoped()
    {
        var global = LoadGlobal().Select(file => file.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var files = Directory.EnumerateFiles(Path.Combine(AppRoot, "Views"), "*.axaml", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(Path.Combine(AppRoot, "Styles"), "*.axaml"))
            .Where(path => !global.Contains(path));
        return files.Select(path => Parse(path, File.ReadAllText(path))).ToList();
    }

    // 解析 <Style Selector="..."> 的直接 Setter，规范化为 "Property=Value"；复杂值（如 Transitions）按属性名计
    private static (string Path, List<(string Selector, HashSet<string> Setters)> Styles) Parse(string path, string text)
    {
        var styles = new List<(string, HashSet<string>)>();
        foreach (Match match in Regex.Matches(text, "<Style\\s+Selector=\"([^\"]+)\"\\s*>(.*?)</Style>", RegexOptions.Singleline))
        {
            var setters = new HashSet<string>(StringComparer.Ordinal);
            foreach (Match setter in Regex.Matches(match.Groups[2].Value, "<Setter\\s+Property=\"([^\"]+)\"(?:\\s+Value=\"([^\"]*)\")?"))
            {
                var value = setter.Groups[2].Success ? Regex.Replace(setter.Groups[2].Value, @"\s+", " ") : "<complex>";
                setters.Add($"{setter.Groups[1].Value}={value}");
            }

            styles.Add((match.Groups[1].Value, setters));
        }

        return (path, styles);
    }
}