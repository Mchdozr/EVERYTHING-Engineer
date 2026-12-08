using TradingBot.Core.Analytics;
using TradingBot.Core.Data;
using TradingBot.Core.Models;

namespace TradingBot.Web.Services;

public sealed class DashboardService(ITradeLogStore store)
{
    public async Task<DashboardViewModel> GetAsync(CancellationToken cancellationToken = default)
    {
        var equity = await store.GetLatestEquityAsync(cancellationToken);
        var equities = (await store.GetRecentEquityAsync(96, cancellationToken)).Reverse().ToList();
        var trades = await store.GetRecentTradesAsync(50, cancellationToken);
        var signals = await store.GetRecentSignalsAsync(40, cancellationToken);
        var positions = await store.GetPositionsAsync(cancellationToken);
        var state = await store.GetBotStateAsync(cancellationToken);
        var backtest = await store.GetLatestBacktestAsync(cancellationToken);
        var lessons = await store.GetRecentLessonsAsync(8, cancellationToken);
        var dayStart = await store.GetDayStartEquityAsync(DateOnly.FromDateTime(DateTime.UtcNow), cancellationToken);

        var perf = PerformanceCalculator.FromEquityAndTrades(
            equities,
            trades,
            dayStart,
            positions.Count);

        return new DashboardViewModel(equity, equities, trades, signals, positions, state, perf, backtest, lessons);
    }

    public Task SetTradingEnabledAsync(bool enabled, CancellationToken cancellationToken = default) =>
        store.SetTradingEnabledAsync(enabled, enabled ? null : "UI kill switch", cancellationToken);

    public Task RequestBacktestAsync(CancellationToken cancellationToken = default) =>
        store.RequestBacktestAsync(cancellationToken);
}

public sealed record DashboardViewModel(
    EquitySnapshotEntry? LatestEquity,
    IReadOnlyList<EquitySnapshotEntry> EquityHistory,
    IReadOnlyList<TradeLogEntry> Trades,
    IReadOnlyList<SignalLogEntry> Signals,
    IReadOnlyList<PositionSnapshotEntry> Positions,
    BotStateEntry State,
    PerformanceSnapshot Performance,
    BacktestResultEntry? Backtest,
    IReadOnlyList<LessonEntry> Lessons);
