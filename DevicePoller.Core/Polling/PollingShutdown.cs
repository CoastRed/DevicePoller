using DevicePoller.Core.Abstractions;

namespace DevicePoller.Core.Polling;

/// <summary>在线程池收尾轮询与客户端，调用线程不等待任何通讯操作</summary>
public static class PollingShutdown
{
    /// <summary>等待已取消的轮询循环结束，再断开并释放客户端；各参数均可为空</summary>
    public static Task ReleaseAsync(Task? loop, CancellationTokenSource? cancellation, IProtocolClient? client)
        => Task.Run(async () =>
        {
            if (loop is not null)
            {
                await loop;
            }

            cancellation?.Dispose();
            if (client is null)
            {
                return;
            }

            try
            {
                client.Disconnect();
            }
            finally
            {
                client.Dispose();
            }
        });
}
