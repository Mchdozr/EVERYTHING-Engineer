using Microsoft.Data.Sqlite;
using TradingBot.Core.Models;

namespace TradingBot.Core.Data;

public interface ITradeLogStore
{
    Task InitializeAsync(CancellationToken cancellationToken = default);
    Task LogTradeAsync(TradeLogEntry entry, CancellationToken cancellationToken = default);
    Task LogSignalAsync(SignalLogEntry entry, CancellationToken cancellationToken = default);
    Task LogEquityAsync(EquitySnapshotEntry entry, CancellationToken cancellationToken = default);
    Task SetDayStartEquityAsync(DateOnly day, decimal equity, CancellationToken cancellationToken = default);
    Task<decimal?> GetDayStartEquityAsync(DateOnly day, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<TradeLogEntry>> GetRecentTradesAsync(int limit = 50, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SignalLogEntry>> GetRecentSignalsAsync(int limit = 50, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<EquitySnapshotEntry>> GetRecentEquityAsync(int limit = 100, CancellationToken cancellationToken = default);
    Task<EquitySnapshotEntry?> GetLatestEquityAsync(CancellationToken cancellationToken = default);

    Task<BotStateEntry> GetBotStateAsync(CancellationToken cancellationToken = default);
    Task SetTradingEnabledAsync(bool enabled, string? haltReason = null, CancellationToken cancellationToken = default);
    Task UpdateBotCycleAsync(DateTime lastCycleUtc, bool marketOpen, string strategyName, decimal peakEquity, string? haltReason = null, CancellationToken cancellationToken = default);
    Task ReplacePositionsAsync(IReadOnlyList<PositionSnapshotEntry> positions, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PositionSnapshotEntry>> GetPositionsAsync(CancellationToken cancellationToken = default);
    Task SaveBacktestResultAsync(BacktestResultEntry entry, CancellationToken cancellationToken = default);
    Task<BacktestResultEntry?> GetLatestBacktestAsync(CancellationToken cancellationToken = default);
    Task RequestBacktestAsync(CancellationToken cancellationToken = default);
    Task<bool> ConsumeBacktestRequestAsync(CancellationToken cancellationToken = default);
    Task SaveLessonAsync(LessonEntry entry, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<LessonEntry>> GetRecentLessonsAsync(int limit = 20, CancellationToken cancellationToken = default);
    Task<DateTime?> GetLatestLessonUtcAsync(CancellationToken cancellationToken = default);
    Task SaveTuningsAsync(string json, CancellationToken cancellationToken = default);
    Task<string?> GetTuningsJsonAsync(CancellationToken cancellationToken = default);
}

public sealed class SqliteTradeLogStore : ITradeLogStore
{
    private readonly string _connectionString;

    public SqliteTradeLogStore(string databasePath)
    {
        var fullPath = Path.GetFullPath(databasePath);
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        _connectionString = new SqliteConnectionStringBuilder { DataSource = fullPath }.ToString();
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        var sql = """
            CREATE TABLE IF NOT EXISTS TradeLogs (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                TimestampUtc TEXT NOT NULL,
                Symbol TEXT NOT NULL,
                Side TEXT NOT NULL,
                EventType TEXT NOT NULL,
                Quantity REAL NULL,
                Price REAL NULL,
                OrderId TEXT NULL,
                Message TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS SignalLogs (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                TimestampUtc TEXT NOT NULL,
                Symbol TEXT NOT NULL,
                Side TEXT NOT NULL,
                Reason TEXT NOT NULL,
                Executed INTEGER NOT NULL,
                RejectionReason TEXT NULL
            );
            CREATE TABLE IF NOT EXISTS EquitySnapshots (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                TimestampUtc TEXT NOT NULL,
                Equity REAL NOT NULL,
                Cash REAL NOT NULL,
                BuyingPower REAL NOT NULL
            );
            CREATE TABLE IF NOT EXISTS DayStartEquity (
                Day TEXT PRIMARY KEY,
                Equity REAL NOT NULL
            );
            CREATE TABLE IF NOT EXISTS BotState (
                Id INTEGER PRIMARY KEY CHECK (Id = 1),
                TradingEnabled INTEGER NOT NULL,
                PeakEquity REAL NOT NULL,
                HaltReason TEXT NULL,
                LastCycleUtc TEXT NULL,
                MarketOpen INTEGER NOT NULL,
                StrategyName TEXT NOT NULL,
                BacktestRequested INTEGER NOT NULL DEFAULT 0
            );
            CREATE TABLE IF NOT EXISTS PositionSnapshots (
                Symbol TEXT PRIMARY KEY,
                Quantity REAL NOT NULL,
                AvgEntryPrice REAL NOT NULL,
                CurrentPrice REAL NOT NULL,
                UnrealizedPl REAL NOT NULL,
                MarketValue REAL NOT NULL,
                TimestampUtc TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS BacktestResults (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                TimestampUtc TEXT NOT NULL,
                StrategyName TEXT NOT NULL,
                Days INTEGER NOT NULL,
                TotalReturnPercent REAL NOT NULL,
                MaxDrawdownPercent REAL NOT NULL,
                WinRate REAL NOT NULL,
                ProfitFactor REAL NOT NULL,
                TradeCount INTEGER NOT NULL,
                Message TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS Lessons (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                TimestampUtc TEXT NOT NULL,
                Conclusion TEXT NOT NULL,
                ActionTaken TEXT NOT NULL,
                Applied INTEGER NOT NULL,
                BeforeReturn REAL NOT NULL,
                AfterReturn REAL NOT NULL,
                BeforeProfitFactor REAL NOT NULL,
                AfterProfitFactor REAL NOT NULL,
                BeforeTrades INTEGER NOT NULL,
                AfterTrades INTEGER NOT NULL
            );
            CREATE TABLE IF NOT EXISTS BotTunings (
                Id INTEGER PRIMARY KEY CHECK (Id = 1),
                Json TEXT NOT NULL,
                UpdatedUtc TEXT NOT NULL
            );
            INSERT OR IGNORE INTO BotState (Id, TradingEnabled, PeakEquity, HaltReason, LastCycleUtc, MarketOpen, StrategyName, BacktestRequested)
            VALUES (1, 1, 0, NULL, NULL, 0, 'Donchian', 0);
            """;

        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task LogTradeAsync(TradeLogEntry entry, CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO TradeLogs (TimestampUtc, Symbol, Side, EventType, Quantity, Price, OrderId, Message)
            VALUES ($ts, $symbol, $side, $event, $qty, $price, $orderId, $message);
            """;
        command.Parameters.AddWithValue("$ts", entry.TimestampUtc.ToString("O"));
        command.Parameters.AddWithValue("$symbol", entry.Symbol);
        command.Parameters.AddWithValue("$side", entry.Side);
        command.Parameters.AddWithValue("$event", entry.EventType);
        command.Parameters.AddWithValue("$qty", (object?)entry.Quantity ?? DBNull.Value);
        command.Parameters.AddWithValue("$price", (object?)entry.Price ?? DBNull.Value);
        command.Parameters.AddWithValue("$orderId", (object?)entry.OrderId ?? DBNull.Value);
        command.Parameters.AddWithValue("$message", entry.Message);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task LogSignalAsync(SignalLogEntry entry, CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO SignalLogs (TimestampUtc, Symbol, Side, Reason, Executed, RejectionReason)
            VALUES ($ts, $symbol, $side, $reason, $executed, $rejection);
            """;
        command.Parameters.AddWithValue("$ts", entry.TimestampUtc.ToString("O"));
        command.Parameters.AddWithValue("$symbol", entry.Symbol);
        command.Parameters.AddWithValue("$side", entry.Side);
        command.Parameters.AddWithValue("$reason", entry.Reason);
        command.Parameters.AddWithValue("$executed", entry.Executed ? 1 : 0);
        command.Parameters.AddWithValue("$rejection", (object?)entry.RejectionReason ?? DBNull.Value);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task LogEquityAsync(EquitySnapshotEntry entry, CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO EquitySnapshots (TimestampUtc, Equity, Cash, BuyingPower)
            VALUES ($ts, $equity, $cash, $bp);
            """;
        command.Parameters.AddWithValue("$ts", entry.TimestampUtc.ToString("O"));
        command.Parameters.AddWithValue("$equity", entry.Equity);
        command.Parameters.AddWithValue("$cash", entry.Cash);
        command.Parameters.AddWithValue("$bp", entry.BuyingPower);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task SetDayStartEquityAsync(DateOnly day, decimal equity, CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO DayStartEquity (Day, Equity) VALUES ($day, $equity)
            ON CONFLICT(Day) DO NOTHING;
            """;
        command.Parameters.AddWithValue("$day", day.ToString("yyyy-MM-dd"));
        command.Parameters.AddWithValue("$equity", equity);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<decimal?> GetDayStartEquityAsync(DateOnly day, CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT Equity FROM DayStartEquity WHERE Day = $day LIMIT 1;";
        command.Parameters.AddWithValue("$day", day.ToString("yyyy-MM-dd"));
        var result = await command.ExecuteScalarAsync(cancellationToken);
        return result is null or DBNull ? null : Convert.ToDecimal(result);
    }

    public async Task<IReadOnlyList<TradeLogEntry>> GetRecentTradesAsync(int limit = 50, CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, TimestampUtc, Symbol, Side, EventType, Quantity, Price, OrderId, Message
            FROM TradeLogs ORDER BY Id DESC LIMIT $limit;
            """;
        command.Parameters.AddWithValue("$limit", limit);
        var list = new List<TradeLogEntry>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            list.Add(new TradeLogEntry
            {
                Id = reader.GetInt64(0),
                TimestampUtc = DateTime.Parse(reader.GetString(1), null, System.Globalization.DateTimeStyles.RoundtripKind),
                Symbol = reader.GetString(2),
                Side = reader.GetString(3),
                EventType = reader.GetString(4),
                Quantity = reader.IsDBNull(5) ? null : reader.GetDecimal(5),
                Price = reader.IsDBNull(6) ? null : reader.GetDecimal(6),
                OrderId = reader.IsDBNull(7) ? null : reader.GetString(7),
                Message = reader.GetString(8)
            });
        }

        return list;
    }

    public async Task<IReadOnlyList<SignalLogEntry>> GetRecentSignalsAsync(int limit = 50, CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, TimestampUtc, Symbol, Side, Reason, Executed, RejectionReason
            FROM SignalLogs ORDER BY Id DESC LIMIT $limit;
            """;
        command.Parameters.AddWithValue("$limit", limit);
        var list = new List<SignalLogEntry>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            list.Add(new SignalLogEntry
            {
                Id = reader.GetInt64(0),
                TimestampUtc = DateTime.Parse(reader.GetString(1), null, System.Globalization.DateTimeStyles.RoundtripKind),
                Symbol = reader.GetString(2),
                Side = reader.GetString(3),
                Reason = reader.GetString(4),
                Executed = reader.GetInt64(5) == 1,
                RejectionReason = reader.IsDBNull(6) ? null : reader.GetString(6)
            });
        }

        return list;
    }

    public async Task<IReadOnlyList<EquitySnapshotEntry>> GetRecentEquityAsync(int limit = 100, CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, TimestampUtc, Equity, Cash, BuyingPower
            FROM EquitySnapshots ORDER BY Id DESC LIMIT $limit;
            """;
        command.Parameters.AddWithValue("$limit", limit);
        var list = new List<EquitySnapshotEntry>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            list.Add(new EquitySnapshotEntry
            {
                Id = reader.GetInt64(0),
                TimestampUtc = DateTime.Parse(reader.GetString(1), null, System.Globalization.DateTimeStyles.RoundtripKind),
                Equity = reader.GetDecimal(2),
                Cash = reader.GetDecimal(3),
                BuyingPower = reader.GetDecimal(4)
            });
        }

        return list;
    }

    public async Task<EquitySnapshotEntry?> GetLatestEquityAsync(CancellationToken cancellationToken = default)
    {
        var list = await GetRecentEquityAsync(1, cancellationToken);
        return list.FirstOrDefault();
    }

    public async Task<BotStateEntry> GetBotStateAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT TradingEnabled, PeakEquity, HaltReason, LastCycleUtc, MarketOpen, StrategyName
            FROM BotState WHERE Id = 1;
            """;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return new BotStateEntry();
        }

        return new BotStateEntry
        {
            TradingEnabled = reader.GetInt64(0) == 1,
            PeakEquity = reader.GetDecimal(1),
            HaltReason = reader.IsDBNull(2) ? null : reader.GetString(2),
            LastCycleUtc = reader.IsDBNull(3)
                ? null
                : DateTime.Parse(reader.GetString(3), null, System.Globalization.DateTimeStyles.RoundtripKind),
            MarketOpen = reader.GetInt64(4) == 1,
            StrategyName = reader.GetString(5)
        };
    }

    public async Task SetTradingEnabledAsync(bool enabled, string? haltReason = null, CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE BotState SET TradingEnabled = $enabled, HaltReason = $reason WHERE Id = 1;
            """;
        command.Parameters.AddWithValue("$enabled", enabled ? 1 : 0);
        command.Parameters.AddWithValue("$reason", (object?)haltReason ?? DBNull.Value);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task UpdateBotCycleAsync(
        DateTime lastCycleUtc,
        bool marketOpen,
        string strategyName,
        decimal peakEquity,
        string? haltReason = null,
        CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE BotState
            SET LastCycleUtc = $ts, MarketOpen = $open, StrategyName = $strategy, PeakEquity = $peak,
                HaltReason = COALESCE($reason, HaltReason)
            WHERE Id = 1;
            """;
        command.Parameters.AddWithValue("$ts", lastCycleUtc.ToString("O"));
        command.Parameters.AddWithValue("$open", marketOpen ? 1 : 0);
        command.Parameters.AddWithValue("$strategy", strategyName);
        command.Parameters.AddWithValue("$peak", peakEquity);
        command.Parameters.AddWithValue("$reason", (object?)haltReason ?? DBNull.Value);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task ReplacePositionsAsync(IReadOnlyList<PositionSnapshotEntry> positions, CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var tx = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
        await using (var clear = connection.CreateCommand())
        {
            clear.Transaction = tx;
            clear.CommandText = "DELETE FROM PositionSnapshots;";
            await clear.ExecuteNonQueryAsync(cancellationToken);
        }

        foreach (var p in positions)
        {
            await using var insert = connection.CreateCommand();
            insert.Transaction = tx;
            insert.CommandText = """
                INSERT INTO PositionSnapshots (Symbol, Quantity, AvgEntryPrice, CurrentPrice, UnrealizedPl, MarketValue, TimestampUtc)
                VALUES ($s, $q, $a, $c, $u, $m, $ts);
                """;
            insert.Parameters.AddWithValue("$s", p.Symbol);
            insert.Parameters.AddWithValue("$q", p.Quantity);
            insert.Parameters.AddWithValue("$a", p.AvgEntryPrice);
            insert.Parameters.AddWithValue("$c", p.CurrentPrice);
            insert.Parameters.AddWithValue("$u", p.UnrealizedPl);
            insert.Parameters.AddWithValue("$m", p.MarketValue);
            insert.Parameters.AddWithValue("$ts", p.TimestampUtc.ToString("O"));
            await insert.ExecuteNonQueryAsync(cancellationToken);
        }

        await tx.CommitAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PositionSnapshotEntry>> GetPositionsAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Symbol, Quantity, AvgEntryPrice, CurrentPrice, UnrealizedPl, MarketValue, TimestampUtc
            FROM PositionSnapshots ORDER BY Symbol;
            """;
        var list = new List<PositionSnapshotEntry>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            list.Add(new PositionSnapshotEntry
            {
                Symbol = reader.GetString(0),
                Quantity = reader.GetDecimal(1),
                AvgEntryPrice = reader.GetDecimal(2),
                CurrentPrice = reader.GetDecimal(3),
                UnrealizedPl = reader.GetDecimal(4),
                MarketValue = reader.GetDecimal(5),
                TimestampUtc = DateTime.Parse(reader.GetString(6), null, System.Globalization.DateTimeStyles.RoundtripKind)
            });
        }

        return list;
    }

    public async Task SaveBacktestResultAsync(BacktestResultEntry entry, CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO BacktestResults
            (TimestampUtc, StrategyName, Days, TotalReturnPercent, MaxDrawdownPercent, WinRate, ProfitFactor, TradeCount, Message)
            VALUES ($ts, $strategy, $days, $ret, $dd, $wr, $pf, $tc, $msg);
            """;
        command.Parameters.AddWithValue("$ts", entry.TimestampUtc.ToString("O"));
        command.Parameters.AddWithValue("$strategy", entry.StrategyName);
        command.Parameters.AddWithValue("$days", entry.Days);
        command.Parameters.AddWithValue("$ret", entry.TotalReturnPercent);
        command.Parameters.AddWithValue("$dd", entry.MaxDrawdownPercent);
        command.Parameters.AddWithValue("$wr", entry.WinRate);
        command.Parameters.AddWithValue("$pf", entry.ProfitFactor);
        command.Parameters.AddWithValue("$tc", entry.TradeCount);
        command.Parameters.AddWithValue("$msg", entry.Message);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<BacktestResultEntry?> GetLatestBacktestAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, TimestampUtc, StrategyName, Days, TotalReturnPercent, MaxDrawdownPercent, WinRate, ProfitFactor, TradeCount, Message
            FROM BacktestResults ORDER BY Id DESC LIMIT 1;
            """;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        return new BacktestResultEntry
        {
            Id = reader.GetInt64(0),
            TimestampUtc = DateTime.Parse(reader.GetString(1), null, System.Globalization.DateTimeStyles.RoundtripKind),
            StrategyName = reader.GetString(2),
            Days = reader.GetInt32(3),
            TotalReturnPercent = reader.GetDecimal(4),
            MaxDrawdownPercent = reader.GetDecimal(5),
            WinRate = reader.GetDecimal(6),
            ProfitFactor = reader.GetDecimal(7),
            TradeCount = reader.GetInt32(8),
            Message = reader.GetString(9)
        };
    }

    public async Task RequestBacktestAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "UPDATE BotState SET BacktestRequested = 1 WHERE Id = 1;";
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<bool> ConsumeBacktestRequestAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT BacktestRequested FROM BotState WHERE Id = 1;";
        var value = await command.ExecuteScalarAsync(cancellationToken);
        var requested = value is not null and not DBNull && Convert.ToInt64(value) == 1;
        if (!requested)
        {
            return false;
        }

        await using var clear = connection.CreateCommand();
        clear.CommandText = "UPDATE BotState SET BacktestRequested = 0 WHERE Id = 1;";
        await clear.ExecuteNonQueryAsync(cancellationToken);
        return true;
    }

    public async Task SaveLessonAsync(LessonEntry entry, CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO Lessons (
                TimestampUtc, Conclusion, ActionTaken, Applied,
                BeforeReturn, AfterReturn, BeforeProfitFactor, AfterProfitFactor,
                BeforeTrades, AfterTrades)
            VALUES (
                $ts, $conclusion, $action, $applied,
                $br, $ar, $bpf, $apf, $bt, $at);
            """;
        command.Parameters.AddWithValue("$ts", entry.TimestampUtc.ToString("O"));
        command.Parameters.AddWithValue("$conclusion", entry.Conclusion);
        command.Parameters.AddWithValue("$action", entry.ActionTaken);
        command.Parameters.AddWithValue("$applied", entry.Applied ? 1 : 0);
        command.Parameters.AddWithValue("$br", entry.BeforeReturn);
        command.Parameters.AddWithValue("$ar", entry.AfterReturn);
        command.Parameters.AddWithValue("$bpf", entry.BeforeProfitFactor);
        command.Parameters.AddWithValue("$apf", entry.AfterProfitFactor);
        command.Parameters.AddWithValue("$bt", entry.BeforeTrades);
        command.Parameters.AddWithValue("$at", entry.AfterTrades);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<LessonEntry>> GetRecentLessonsAsync(int limit = 20, CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, TimestampUtc, Conclusion, ActionTaken, Applied,
                   BeforeReturn, AfterReturn, BeforeProfitFactor, AfterProfitFactor,
                   BeforeTrades, AfterTrades
            FROM Lessons
            ORDER BY Id DESC
            LIMIT $limit;
            """;
        command.Parameters.AddWithValue("$limit", limit);
        var list = new List<LessonEntry>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            list.Add(new LessonEntry
            {
                Id = reader.GetInt64(0),
                TimestampUtc = DateTime.Parse(reader.GetString(1), null, System.Globalization.DateTimeStyles.RoundtripKind),
                Conclusion = reader.GetString(2),
                ActionTaken = reader.GetString(3),
                Applied = reader.GetInt64(4) == 1,
                BeforeReturn = Convert.ToDecimal(reader.GetDouble(5)),
                AfterReturn = Convert.ToDecimal(reader.GetDouble(6)),
                BeforeProfitFactor = Convert.ToDecimal(reader.GetDouble(7)),
                AfterProfitFactor = Convert.ToDecimal(reader.GetDouble(8)),
                BeforeTrades = reader.GetInt32(9),
                AfterTrades = reader.GetInt32(10)
            });
        }

        return list;
    }

    public async Task<DateTime?> GetLatestLessonUtcAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT TimestampUtc FROM Lessons ORDER BY Id DESC LIMIT 1;";
        var value = await command.ExecuteScalarAsync(cancellationToken);
        if (value is null or DBNull)
        {
            return null;
        }

        return DateTime.Parse(Convert.ToString(value)!, null, System.Globalization.DateTimeStyles.RoundtripKind);
    }

    public async Task SaveTuningsAsync(string json, CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO BotTunings (Id, Json, UpdatedUtc) VALUES (1, $json, $ts)
            ON CONFLICT(Id) DO UPDATE SET Json = excluded.Json, UpdatedUtc = excluded.UpdatedUtc;
            """;
        command.Parameters.AddWithValue("$json", json);
        command.Parameters.AddWithValue("$ts", DateTime.UtcNow.ToString("O"));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<string?> GetTuningsJsonAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT Json FROM BotTunings WHERE Id = 1 LIMIT 1;";
        var value = await command.ExecuteScalarAsync(cancellationToken);
        return value is null or DBNull ? null : Convert.ToString(value);
    }
}
