using DevicePoller.Core.Abstractions;
using DevicePoller.Core.Logging;
using Microsoft.Extensions.Logging;
using System.Net.Sockets;

namespace DevicePoller.Core.Client;

/// <summary>
/// 弹性客户端装饰器：信号量串行化所有操作，多线程调用同一实例安全，上层无感知
/// 显式 Connect 成功后，读操作遇断线自动重连并重试一次（对应 HslCommunication 长连接模式）；写操作不重发
/// 重连过程留痕：中断重连 Warning、透明重连失败 Warning、重连失败 Error（均按键限流）
/// </summary>
public sealed class ResilientProtocolClient : IProtocolClient
{
    #region 字段与生命周期

    private readonly IProtocolClient _inner;
    private readonly ILogger? _logger;
    private readonly string _connectionName;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly LogRateLimiter _reconnectLimiter = new();
    private bool _connectRequested;
    private bool _disposed;

    public ResilientProtocolClient(IProtocolClient inner, ILogger? logger = null, string? connectionName = null)
    {
        _inner = inner;
        _logger = logger;
        _connectionName = connectionName ?? string.Empty;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _gate.Wait();
        try
        {
            _inner.Dispose();
        }
        finally
        {
            _gate.Release();
        }

        _gate.Dispose();
        _disposed = true;
    }

    #endregion

    #region 连接管理

    public bool IsConnected => _inner.IsConnected;

    public void Connect()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        _gate.Wait();
        try
        {
            _inner.Connect();
            _connectRequested = true;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Disconnect()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        _gate.Wait();
        try
        {
            _inner.Disconnect();
            // 显式断开 = 停止自动重连，保留 UI 断开语义
            _connectRequested = false;
        }
        finally
        {
            _gate.Release();
        }
    }

    #endregion

    #region 数据读写

    public bool[] ReadCoils(byte slaveId, ushort start, ushort count)
        => ExecuteWithRetry(() => _inner.ReadCoils(slaveId, start, count));

    public bool[] ReadDiscreteInputs(byte slaveId, ushort start, ushort count)
        => ExecuteWithRetry(() => _inner.ReadDiscreteInputs(slaveId, start, count));

    public ushort[] ReadHoldingRegisters(byte slaveId, ushort start, ushort count, int blockRegisters = 0)
        => ExecuteWithRetry(() => _inner.ReadHoldingRegisters(slaveId, start, count, blockRegisters));

    public ushort[] ReadInputRegisters(byte slaveId, ushort start, ushort count, int blockRegisters = 0)
        => ExecuteWithRetry(() => _inner.ReadInputRegisters(slaveId, start, count, blockRegisters));

    public void WriteSingleCoil(byte slaveId, ushort start, bool value)
        => ExecuteWrite(() => _inner.WriteSingleCoil(slaveId, start, value));

    public void WriteMultipleCoils(byte slaveId, ushort start, bool[] values)
        => ExecuteWrite(() => _inner.WriteMultipleCoils(slaveId, start, values));

    public void WriteSingleRegister(byte slaveId, ushort start, ushort value)
        => ExecuteWrite(() => _inner.WriteSingleRegister(slaveId, start, value));

    public void WriteMultipleRegisters(byte slaveId, ushort start, ushort[] values, int blockRegisters = 0)
        => ExecuteWrite(() => _inner.WriteMultipleRegisters(slaveId, start, values, blockRegisters));

    #endregion

    #region 私有辅助

    private T ExecuteWithRetry<T>(Func<T> operation)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        _gate.Wait();
        try
        {
            EnsureConnected();
            try
            {
                return operation();
            }
            catch (Exception ex) when (IsConnectionFailure(ex))
            {
                // 断线重连一次后重试；仍失败抛出重试产生的异常
                LogReconnectAttempt(ex);
                ReconnectCore();
                return operation();
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    // 写请求可能已经发出，重发会造成重复写入：只执行一次，通讯失败时复位连接并报告结果未知
    private void ExecuteWrite(Action operation)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        _gate.Wait();
        try
        {
            EnsureConnected();
            try
            {
                operation();
            }
            catch (Exception ex) when (IsConnectionFailure(ex))
            {
                LogWriteUnknown(ex);
                // 只重建连接不重发请求
                try
                {
                    ReconnectCore();
                }
                catch
                {
                    // 重连失败已记日志，留给下一次操作处理
                }

                throw new WriteOutcomeUnknownException(ex);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    // 未请求过连接（未显式 Connect）时拒绝操作；请求过但已断开时透明重连
    private void EnsureConnected()
    {
        if (!_connectRequested)
        {
            throw new InvalidOperationException("未建立连接，请先调用 Connect");
        }

        if (!_inner.IsConnected)
        {
            try
            {
                _inner.Connect();
            }
            catch (Exception ex)
            {
                LogTransparentReconnectFailure(ex);
                throw;
            }
        }
    }

    private void ReconnectCore()
    {
        try
        {
            _inner.Disconnect();
        }
        catch
        {
            // 断开失败不阻断重连
        }

        try
        {
            _inner.Connect();
        }
        catch (Exception ex)
        {
            LogReconnectFailure(ex);
            throw;
        }
    }

    // 重连类日志按（阶段 + 异常）限流，避免高频轮询下每周期重复记录
    private void LogReconnectAttempt(Exception ex)
    {
        if (_logger is not null && _reconnectLimiter.ShouldLog(ReconnectKey("中断", ex)))
        {
            _logger.LogWarning(ex, "连接中断，自动重连后重试 连接={Connection}", _connectionName);
        }
    }

    private void LogWriteUnknown(Exception ex)
    {
        if (_logger is not null && _reconnectLimiter.ShouldLog(ReconnectKey("写入", ex)))
        {
            _logger.LogWarning(ex, "写入未收到确认，不自动重发 连接={Connection}", _connectionName);
        }
    }

    private void LogTransparentReconnectFailure(Exception ex)
    {
        if (_logger is not null && _reconnectLimiter.ShouldLog(ReconnectKey("透明重连", ex)))
        {
            _logger.LogWarning(ex, "检测到断线，透明重连失败 连接={Connection}", _connectionName);
        }
    }

    private void LogReconnectFailure(Exception ex)
    {
        if (_logger is not null && _reconnectLimiter.ShouldLog(ReconnectKey("重连失败", ex)))
        {
            _logger.LogError(ex, "自动重连失败 连接={Connection}", _connectionName);
        }
    }

    private static string ReconnectKey(string stage, Exception ex)
        => $"{stage}|{ex.GetType().Name}|{ex.Message}";

    // 连接类异常触发重连重试；ModbusException 等协议类异常原样抛出
    private static bool IsConnectionFailure(Exception ex)
        => ex is IOException or SocketException or TimeoutException or ObjectDisposedException;

    #endregion
}
