using Serilog.Core;
using Serilog.Events;

namespace DevicePoller.Core.Tests.TestDoubles;

/// <summary>收集全部日志事件的 Serilog 测试 sink</summary>
public sealed class CapturingSerilogSink : ILogEventSink
{
    public List<LogEvent> Events { get; } = [];

    public void Emit(LogEvent logEvent)
        => Events.Add(logEvent);

    /// <summary>渲染指定事件的模板消息（含属性值；字符串属性带引号，与文件模板 lj 格式不同）</summary>
    public static string Render(LogEvent logEvent)
    {
        var writer = new StringWriter();
        logEvent.RenderMessage(writer);
        return writer.ToString();
    }

    /// <summary>读取结构化属性的标量值（不存在或非标量返回 null）</summary>
    public static string? Property(LogEvent logEvent, string name)
        => logEvent.Properties.TryGetValue(name, out var value) ? (value as ScalarValue)?.Value?.ToString() : null;
}