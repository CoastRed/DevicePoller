namespace DevicePoller.Core.Logging;

/// <summary>按连接名分发通讯记录；没有订阅者时调用方不构造记录</summary>
public sealed class CommunicationTraceHub
{
    private readonly object _sync = new();
    private readonly Dictionary<string, List<Action<CommunicationRecord>>> _subscribers = new(StringComparer.Ordinal);

    public bool IsActive(string connection)
    {
        lock (_sync)
        {
            return _subscribers.ContainsKey(connection);
        }
    }

    /// <summary>订阅指定连接的记录，释放返回值即退订；回调在发起请求的线程上执行</summary>
    public IDisposable Subscribe(string connection, Action<CommunicationRecord> handler)
    {
        lock (_sync)
        {
            if (!_subscribers.TryGetValue(connection, out var handlers))
            {
                _subscribers[connection] = handlers = [];
            }

            handlers.Add(handler);
        }

        return new Subscription(this, connection, handler);
    }

    public void Publish(CommunicationRecord record)
    {
        Action<CommunicationRecord>[] handlers;
        lock (_sync)
        {
            if (!_subscribers.TryGetValue(record.Connection, out var registered))
            {
                return;
            }

            handlers = [.. registered];
        }

        foreach (var handler in handlers)
        {
            handler(record);
        }
    }

    private void Unsubscribe(string connection, Action<CommunicationRecord> handler)
    {
        lock (_sync)
        {
            if (_subscribers.TryGetValue(connection, out var handlers) && handlers.Remove(handler) && handlers.Count == 0)
            {
                _subscribers.Remove(connection);
            }
        }
    }

    private sealed class Subscription(CommunicationTraceHub hub, string connection, Action<CommunicationRecord> handler) : IDisposable
    {
        public void Dispose() => hub.Unsubscribe(connection, handler);
    }
}
