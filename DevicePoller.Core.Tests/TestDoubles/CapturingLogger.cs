using Microsoft.Extensions.Logging;

namespace DevicePoller.Core.Tests.TestDoubles;

/// <summary>捕获 MEL 日志记录的测试 logger：保留等级、异常与渲染后的消息</summary>
public sealed class CapturingLogger : ILogger
{
    public List<(LogLevel Level, Exception? Exception, string Message)> Entries { get; } = [];

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull
        => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        => Entries.Add((logLevel, exception, formatter(state, exception)));
}