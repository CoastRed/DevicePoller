using System.Globalization;
using DevicePoller.Core.Modbus;
using Microsoft.Data.Sqlite;

namespace DevicePoller.Core.History;

/// <summary>SQLite 历史库：首次写入时才建库；采样表按时间聚簇，时间段查询与按时间清理都走主键</summary>
public sealed class SqliteHistoryStore(string databasePath) : IHistoryStore
{
    #region 字段

    private readonly object _sync = new();
    private readonly Dictionary<HistorySeries, long> _seriesIds = [];
    private SqliteConnection? _connection;

    #endregion

    #region 读写

    public void Append(IReadOnlyList<HistorySample> samples)
    {
        lock (_sync)
        {
            var connection = Open();
            using var transaction = connection.BeginTransaction();
            using var insert = connection.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandText = "INSERT OR REPLACE INTO samples (ts, series_id, value) VALUES ($ts, $series, $value)";
            var time = insert.Parameters.Add("$ts", SqliteType.Integer);
            var series = insert.Parameters.Add("$series", SqliteType.Integer);
            var value = insert.CreateParameter();
            value.ParameterName = "$value";
            insert.Parameters.Add(value);

            var added = new List<HistorySeries>();
            foreach (var sample in samples)
            {
                if (!_seriesIds.TryGetValue(sample.Series, out var id))
                {
                    id = UpsertSeries(connection, transaction, sample.Series);
                    _seriesIds.Add(sample.Series, id);
                    added.Add(sample.Series);
                }

                time.Value = sample.Time.ToUnixTimeMilliseconds();
                series.Value = id;
                value.Value = sample.Value ?? DBNull.Value;
                insert.ExecuteNonQuery();
            }

            try
            {
                transaction.Commit();
            }
            catch
            {
                // 提交失败时本批新建的曲线行也已回滚
                added.ForEach(item => _seriesIds.Remove(item));
                throw;
            }
        }
    }

    public IEnumerable<HistorySample> Query(DateTimeOffset from, DateTimeOffset to)
    {
        if (!File.Exists(databasePath))
        {
            yield break;
        }

        // 读取用独立连接：WAL 下不阻塞后台写入
        using var connection = CreateConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT s.ts, s.value, c.connection, c.slave_id, c.function_code, c.address, c.data_type, c.bit_index, c.name, c.unit
            FROM samples s JOIN series c ON c.id = s.series_id
            WHERE s.ts BETWEEN $from AND $to
            ORDER BY s.ts, s.series_id
            """;
        command.Parameters.AddWithValue("$from", from.ToUnixTimeMilliseconds());
        command.Parameters.AddWithValue("$to", to.ToUnixTimeMilliseconds());
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var bit = reader.GetInt32(7);
            var series = new HistorySeries(
                reader.GetString(2),
                (byte)reader.GetInt32(3),
                (ModbusFunctionCode)reader.GetInt32(4),
                (ushort)reader.GetInt32(5),
                (RegisterDataType)reader.GetInt32(6),
                bit < 0 ? null : bit,
                reader.GetString(8),
                reader.GetString(9));
            yield return new HistorySample(
                series,
                DateTimeOffset.FromUnixTimeMilliseconds(reader.GetInt64(0)),
                reader.IsDBNull(1) ? null : reader.GetValue(1));
        }
    }

    public void Prune(DateTimeOffset now, TimeSpan retention, long maxBytes)
    {
        lock (_sync)
        {
            if (_connection is null && !File.Exists(databasePath))
            {
                return;
            }

            Open();
            Execute("DELETE FROM samples WHERE ts < $limit", ("$limit", (now - retention).ToUnixTimeMilliseconds()));

            // 每次删掉最早的约一成，直到占用回到上限以内
            while (UsedBytes() > maxBytes)
            {
                var count = Scalar("SELECT COUNT(*) FROM samples");
                if (count == 0)
                {
                    break;
                }

                Execute(
                    "DELETE FROM samples WHERE ts <= (SELECT ts FROM samples ORDER BY ts LIMIT 1 OFFSET $offset)",
                    ("$offset", count / 10));
            }

            Drain("PRAGMA incremental_vacuum");
            Drain("PRAGMA wal_checkpoint(TRUNCATE)");
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            _connection?.Dispose();
            _connection = null;
        }
    }

    #endregion

    #region 私有辅助

    private SqliteConnection CreateConnection() => new(new SqliteConnectionStringBuilder
    {
        DataSource = databasePath,
        Mode = SqliteOpenMode.ReadWriteCreate,
        Pooling = false,
    }.ToString());

    private SqliteConnection Open()
    {
        if (_connection is not null)
        {
            return _connection;
        }

        var directory = Path.GetDirectoryName(databasePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var connection = CreateConnection();
        connection.Open();
        _connection = connection;
        // auto_vacuum 须在建表前设置，清理后才能把空间还给文件系统
        Drain("PRAGMA auto_vacuum = INCREMENTAL");
        Drain("PRAGMA journal_mode = WAL");
        Drain("PRAGMA synchronous = NORMAL");
        Drain("""
            CREATE TABLE IF NOT EXISTS series (
                id            INTEGER PRIMARY KEY,
                connection    TEXT NOT NULL,
                slave_id      INTEGER NOT NULL,
                function_code INTEGER NOT NULL,
                address       INTEGER NOT NULL,
                data_type     INTEGER NOT NULL,
                bit_index     INTEGER NOT NULL,
                unit          TEXT NOT NULL,
                name          TEXT NOT NULL,
                UNIQUE (connection, slave_id, function_code, address, data_type, bit_index, unit)
            );
            CREATE TABLE IF NOT EXISTS samples (
                ts        INTEGER NOT NULL,
                series_id INTEGER NOT NULL,
                value,
                PRIMARY KEY (ts, series_id)
            ) WITHOUT ROWID;
            """);
        return connection;
    }

    private static long UpsertSeries(SqliteConnection connection, SqliteTransaction transaction, HistorySeries series)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO series (connection, slave_id, function_code, address, data_type, bit_index, unit, name)
            VALUES ($connection, $slave, $function, $address, $type, $bit, $unit, $name)
            ON CONFLICT (connection, slave_id, function_code, address, data_type, bit_index, unit) DO UPDATE SET name = excluded.name
            RETURNING id
            """;
        command.Parameters.AddWithValue("$connection", series.ConnectionName);
        command.Parameters.AddWithValue("$slave", series.SlaveId);
        command.Parameters.AddWithValue("$function", (int)series.FunctionCode);
        command.Parameters.AddWithValue("$address", series.Address);
        command.Parameters.AddWithValue("$type", (int)series.DataType);
        command.Parameters.AddWithValue("$bit", series.BitIndex ?? -1);
        command.Parameters.AddWithValue("$unit", series.Unit);
        command.Parameters.AddWithValue("$name", series.Name);
        return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    // 不含已释放的空闲页
    private long UsedBytes()
        => (Scalar("PRAGMA page_count") - Scalar("PRAGMA freelist_count")) * Scalar("PRAGMA page_size");

    private long Scalar(string sql)
    {
        using var command = _connection!.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private void Execute(string sql, (string Name, long Value) parameter)
    {
        using var command = _connection!.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue(parameter.Name, parameter.Value);
        command.ExecuteNonQuery();
    }

    // 部分 PRAGMA 按行推进，需读完结果集才算执行完
    private void Drain(string sql)
    {
        using var command = _connection!.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        do
        {
            while (reader.Read())
            {
            }
        }
        while (reader.NextResult());
    }

    #endregion
}
