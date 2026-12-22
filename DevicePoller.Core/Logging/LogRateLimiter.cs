using System.Diagnostics;

namespace DevicePoller.Core.Logging;

/// <summary>按键限流：同一键在窗口期内只放行一次，用于高频轮询下重复告警去重</summary>
public sealed class LogRateLimiter
{
    #region 字段与构造

    private const int MaxEntries = 64;

    private readonly TimeSpan _window;
    private readonly Dictionary<string, long> _lastTicks = [];
    private readonly object _gate = new();

    public LogRateLimiter(TimeSpan? window = null)
    {
        _window = window ?? TimeSpan.FromSeconds(10);
    }

    #endregion

    #region 限流判定

    /// <summary>窗口期内该键首次出现返回 true，否则 false</summary>
    public bool ShouldLog(string key)
    {
        lock (_gate)
        {
            var now = Stopwatch.GetTimestamp();
            if (_lastTicks.TryGetValue(key, out var last) && Stopwatch.GetElapsedTime(last) < _window)
            {
                return false;
            }

            _lastTicks[key] = now;
            if (_lastTicks.Count > MaxEntries)
            {
                // 异常消息种类过多时防止字典无限增长：先清过期项，仍超限则整体重置
                var expired = _lastTicks.Where(pair => Stopwatch.GetElapsedTime(pair.Value) >= _window).Select(pair => pair.Key).ToArray();
                foreach (var item in expired)
                {
                    _lastTicks.Remove(item);
                }

                if (_lastTicks.Count > MaxEntries)
                {
                    _lastTicks.Clear();
                }
            }

            return true;
        }
    }

    #endregion
}