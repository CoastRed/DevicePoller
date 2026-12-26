namespace DevicePoller.Core.History;

/// <summary>实时曲线的定长缓冲：超出容量丢最早的采样</summary>
public sealed class TrendBuffer(int capacity = TrendBuffer.DefaultCapacity)
{
    public const int DefaultCapacity = 7200;

    private readonly Queue<(DateTime Time, double Value)> _samples = new();

    public void Add(DateTime time, double value)
    {
        if (_samples.Count == capacity)
        {
            _samples.Dequeue();
        }

        _samples.Enqueue((time, value));
    }

    public TrendData Snapshot()
    {
        var times = new DateTime[_samples.Count];
        var values = new double[_samples.Count];
        var i = 0;
        foreach (var (time, value) in _samples)
        {
            times[i] = time;
            values[i++] = value;
        }

        return new TrendData(times, values);
    }
}
