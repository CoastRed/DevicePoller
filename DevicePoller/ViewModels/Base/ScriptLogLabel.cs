namespace DevicePoller.ViewModels.Base;

/// <summary>脚本产生的日志条目在方向标签后附带脚本名，便于分辨是哪条自动回复发出</summary>
public static class ScriptLogLabel
{
    /// <summary>把脚本名拼到方向标签后；无脚本名或标签为空（系统条目）时原样返回</summary>
    public static string WithSource(string label, string? sourceName)
        => string.IsNullOrEmpty(label) || string.IsNullOrWhiteSpace(sourceName) ? label : $"{label} · {sourceName.Trim()}";
}