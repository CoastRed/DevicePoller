using Serilog;

namespace DevicePoller.Services;

/// <summary>轮询周期日志：每周期 Debug 摘要；失败出现记 Warning、恢复记 Information，避免高频轮询在默认等级下刷屏</summary>
public sealed class PollingCycleReporter
{
    #region 字段与构造

    private readonly ILogger _logger;
    private readonly string _connectionName;
    private bool _hasFailure;

    public PollingCycleReporter(string connectionName)
        : this(Log.ForContext<PollingCycleReporter>(), connectionName)
    {
    }

    public PollingCycleReporter(ILogger logger, string connectionName)
    {
        _logger = logger;
        _connectionName = connectionName;
    }

    #endregion

    #region 周期上报

    /// <summary>每周期结束上报：total 本轮点位数、failed 失败数、elapsedMs 耗时</summary>
    public void Report(int total, int failed, long elapsedMs)
    {
        _logger.Debug("轮询周期 连接={Connection} 点位={Total} 失败={Failed} 耗时={ElapsedMs}ms", _connectionName, total, failed, elapsedMs);
        if (failed > 0)
        {
            if (!_hasFailure)
            {
                _hasFailure = true;
                _logger.Warning("轮询出现失败 连接={Connection} 失败={Failed}/{Total}", _connectionName, failed, total);
            }

            return;
        }

        if (_hasFailure)
        {
            _hasFailure = false;
            _logger.Information("轮询恢复正常 连接={Connection} 点位={Total}", _connectionName, total);
        }
    }

    #endregion
}