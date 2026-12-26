namespace DevicePoller.Core.Logging;

/// <summary>一次 Modbus 请求的记录；Function 为协议功能码，Error 为 null 表示成功</summary>
public sealed record CommunicationRecord(
    DateTimeOffset Timestamp,
    string Connection,
    byte SlaveId,
    byte Function,
    ushort Address,
    int Count,
    long ElapsedMilliseconds,
    string? Error,
    int? ExceptionCode)
{
    public bool IsWrite => Function is 5 or 6 or 15 or 16;
}
