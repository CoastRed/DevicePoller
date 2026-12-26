namespace DevicePoller.Core.Client;

/// <summary>写请求可能已经发出但未收到确认，设备是否执行未知；需读回确认，不可自动重发</summary>
public sealed class WriteOutcomeUnknownException(Exception innerException)
    : Exception("写入结果未知，请读回确认", innerException);
