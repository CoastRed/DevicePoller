using System.IO.Ports;

namespace DevicePoller.Core.Serial;

/// <summary>基于 System.IO.Ports.SerialPort 的异步串口会话实现（通过 BaseStream 真异步规避同步回调死锁）</summary>
public sealed class SystemSerialSession : ISerialSession
{
    #region 字段与构造

    private const int ReadBufferSize = 4096;

    private readonly SemaphoreSlim _lifecycleGate = new(1, 1);
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private SerialPort? _port;
    private CancellationTokenSource? _readCts;
    private Task? _readLoopTask;
    private volatile bool _isOpen;
    private volatile bool _manualClosing;
    private bool _disposed;

    public SystemSerialSession(SerialSessionSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Settings = settings;
    }

    #endregion

    #region 状态与事件

    /// <inheritdoc />
    public SerialSessionSettings Settings { get; }

    /// <inheritdoc />
    public bool IsOpen => _isOpen;

    /// <inheritdoc />
    public SerialPinState PinState { get; private set; } = SerialPinState.Unsupported;

    /// <inheritdoc />
    public event EventHandler<SerialDataReceivedEventArgs>? DataReceived;

    /// <inheritdoc />
    public event EventHandler<SerialStateChangedEventArgs>? StateChanged;

    /// <inheritdoc />
    public event EventHandler<SerialPinChangedEventArgs>? PinChanged;

    #endregion

    #region 连接管理

    /// <inheritdoc />
    public async Task OpenAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        await _lifecycleGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_isOpen)
            {
                return;
            }

            if (!Settings.TryValidate(out var errorKey))
            {
                throw new InvalidOperationException($"串口参数无效: {errorKey}");
            }

            var port = new SerialPort(Settings.PortName.Trim())
            {
                BaudRate = Settings.BaudRate,
                DataBits = Settings.DataBits,
                Parity = MapParity(Settings.Parity),
                StopBits = MapStopBits(Settings.StopBits),
                Handshake = MapHandshake(Settings.Handshake),
                DtrEnable = Settings.DtrEnable,
                ReadBufferSize = 64 * 1024,
                WriteBufferSize = 64 * 1024,
            };

            if (!Settings.IsRtsControlledByHardware)
            {
                port.RtsEnable = Settings.RtsEnable;
            }

            try
            {
                port.Open();
            }
            catch
            {
                port.Dispose();
                throw;
            }

            _manualClosing = false;
            _port = port;
            _isOpen = true;
            PinState = ReadPinStateSafe(port);
            port.PinChanged += OnPortPinChanged;

            _readCts = new CancellationTokenSource();
            _readLoopTask = Task.Run(() => ReadLoopAsync(port, _readCts.Token), CancellationToken.None);
        }
        finally
        {
            _lifecycleGate.Release();
        }

        StateChanged?.Invoke(this, new SerialStateChangedEventArgs
        {
            IsOpen = true,
            IsUnexpectedDisconnect = false,
            Message = Settings.PortName,
        });
    }

    /// <inheritdoc />
    public async Task CloseAsync()
    {
        var wasOpen = false;
        await _lifecycleGate.WaitAsync().ConfigureAwait(false);
        try
        {
            wasOpen = _isOpen;
            _manualClosing = true;
            await CloseInternalLockedAsync().ConfigureAwait(false);
        }
        finally
        {
            _lifecycleGate.Release();
        }

        if (wasOpen)
        {
            StateChanged?.Invoke(this, new SerialStateChangedEventArgs
            {
                IsOpen = false,
                IsUnexpectedDisconnect = false,
                Message = Settings.PortName,
            });
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await CloseAsync().ConfigureAwait(false);
        _lifecycleGate.Dispose();
        _writeGate.Dispose();
    }

    #endregion

    #region 数据读写与硬件引脚

    /// <inheritdoc />
    public async Task SendAsync(byte[] data, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (data.Length == 0)
        {
            return;
        }

        var port = _port;
        if (!_isOpen || port is null || !port.IsOpen)
        {
            throw new InvalidOperationException("串口尚未打开");
        }

        await _writeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await port.BaseStream.WriteAsync(data.AsMemory(), cancellationToken).ConfigureAwait(false);
            await port.BaseStream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (IsDisconnectException(ex) && !cancellationToken.IsCancellationRequested)
        {
            await HandleUnexpectedDisconnectAsync(ex.Message).ConfigureAwait(false);
            throw;
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <inheritdoc />
    public void SetDtr(bool enabled)
    {
        var port = _port;
        if (!_isOpen || port is null || !port.IsOpen)
        {
            return;
        }

        port.DtrEnable = enabled;
    }

    /// <inheritdoc />
    public void SetRts(bool enabled)
    {
        if (Settings.IsRtsControlledByHardware)
        {
            return;
        }

        var port = _port;
        if (!_isOpen || port is null || !port.IsOpen)
        {
            return;
        }

        port.RtsEnable = enabled;
    }

    /// <inheritdoc />
    public async Task SendBreakAsync(int durationMilliseconds = 100, CancellationToken cancellationToken = default)
    {
        var port = _port;
        if (!_isOpen || port is null || !port.IsOpen)
        {
            return;
        }

        var clamped = Math.Clamp(durationMilliseconds, 10, 2000);
        port.BreakState = true;
        try
        {
            await Task.Delay(clamped, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (port.IsOpen)
            {
                port.BreakState = false;
            }
        }
    }

    #endregion

    #region 私有辅助

    private async Task ReadLoopAsync(SerialPort port, CancellationToken cancellationToken)
    {
        var buffer = new byte[ReadBufferSize];
        try
        {
            var stream = port.BaseStream;
            while (!cancellationToken.IsCancellationRequested && port.IsOpen)
            {
                var bytesRead = await stream.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false);
                if (bytesRead <= 0)
                {
                    continue;
                }

                var copy = new byte[bytesRead];
                Buffer.BlockCopy(buffer, 0, copy, 0, bytesRead);
                DataReceived?.Invoke(this, new SerialDataReceivedEventArgs { Data = copy });
            }
        }
        catch (OperationCanceledException)
        {
            // 手动关闭串口导致的正常取消
        }
        catch (Exception ex) when (IsDisconnectException(ex))
        {
            if (!_manualClosing && !cancellationToken.IsCancellationRequested)
            {
                await HandleUnexpectedDisconnectAsync(ex.Message).ConfigureAwait(false);
            }
        }
    }

    private async Task HandleUnexpectedDisconnectAsync(string reason)
    {
        var notify = false;
        await _lifecycleGate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_isOpen && !_manualClosing)
            {
                notify = true;
                await CloseInternalLockedAsync(waitForReadLoop: false).ConfigureAwait(false);
            }
        }
        finally
        {
            _lifecycleGate.Release();
        }

        if (notify)
        {
            StateChanged?.Invoke(this, new SerialStateChangedEventArgs
            {
                IsOpen = false,
                IsUnexpectedDisconnect = true,
                Message = reason,
            });
        }
    }

    private async Task CloseInternalLockedAsync(bool waitForReadLoop = true)
    {
        _isOpen = false;
        PinState = SerialPinState.Unsupported;

        var cts = _readCts;
        _readCts = null;
        if (cts is not null)
        {
            try
            {
                await cts.CancelAsync().ConfigureAwait(false);
            }
            catch
            {
                // 取消过程忽略已释放异常
            }
        }

        var port = _port;
        _port = null;
        if (port is not null)
        {
            port.PinChanged -= OnPortPinChanged;
            try
            {
                if (port.IsOpen)
                {
                    port.Close();
                }
            }
            catch
            {
                // 拔线场景关闭句柄可能抛 IOException，继续 Dispose 释放资源
            }
            finally
            {
                port.Dispose();
            }
        }

        var loopTask = _readLoopTask;
        _readLoopTask = null;
        if (waitForReadLoop && loopTask is not null)
        {
            try
            {
                await loopTask.WaitAsync(TimeSpan.FromMilliseconds(500)).ConfigureAwait(false);
            }
            catch
            {
                // 超时或任务异常不再阻塞关闭流程
            }
        }

        cts?.Dispose();
    }

    private void OnPortPinChanged(object sender, System.IO.Ports.SerialPinChangedEventArgs e)
    {
        var port = _port;
        if (!_isOpen || port is null)
        {
            return;
        }

        var snapshot = ReadPinStateSafe(port);
        PinState = snapshot;
        PinChanged?.Invoke(this, new SerialPinChangedEventArgs { PinState = snapshot });
    }

    private static SerialPinState ReadPinStateSafe(SerialPort port)
    {
        try
        {
            return new SerialPinState(port.CtsHolding, port.DsrHolding, port.CDHolding, IsSupported: true);
        }
        catch
        {
            return SerialPinState.Unsupported;
        }
    }

    private static bool IsDisconnectException(Exception ex)
        => ex is IOException or UnauthorizedAccessException or InvalidOperationException or ObjectDisposedException;

    private static Parity MapParity(SerialPortParity parity) => parity switch
    {
        SerialPortParity.Odd => Parity.Odd,
        SerialPortParity.Even => Parity.Even,
        SerialPortParity.Mark => Parity.Mark,
        SerialPortParity.Space => Parity.Space,
        _ => Parity.None,
    };

    private static StopBits MapStopBits(SerialPortStopBits stopBits) => stopBits switch
    {
        SerialPortStopBits.OnePointFive => StopBits.OnePointFive,
        SerialPortStopBits.Two => StopBits.Two,
        _ => StopBits.One,
    };

    private static Handshake MapHandshake(SerialHandshake handshake) => handshake switch
    {
        SerialHandshake.RequestToSend => Handshake.RequestToSend,
        SerialHandshake.XOnXOff => Handshake.XOnXOff,
        SerialHandshake.RequestToSendXOnXOff => Handshake.RequestToSendXOnXOff,
        _ => Handshake.None,
    };

    #endregion
}

/// <summary>默认串口会话工厂（基于 System.IO.Ports）</summary>
public sealed class SystemSerialSessionFactory : ISerialSessionFactory
{
    /// <inheritdoc />
    public ISerialSession Create(SerialSessionSettings settings) => new SystemSerialSession(settings);
}