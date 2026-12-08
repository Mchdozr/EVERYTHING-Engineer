using TradingBot.Core.Models;

namespace TradingBot.Core.Analytics;

public static class PerformanceCalculator
{
    public static PerformanceSnapshot FromEquityAndTrades(
        IReadOnlyList<EquitySnapshotEntry> equityHistoryOldestFirst,
        IReadOnlyList<TradeLogEntry> trades,
        decimal? dayStartEquity,
        int openPositions)
    {
        var latest = equityHistoryOldestFirst.LastOrDefault();
        var dayPnl = 0m;
        if (latest is not null && dayStartEquity is > 0)
        {
            dayPnl = (latest.Equity - dayStartEquity.Value) / dayStartEquity.Value;
        }

        var maxDd = 0m;
        if (equityHistoryOldestFirst.Count > 0)
        {
            var peak = equityHistoryOldestFirst[0].Equity;
            foreach (var point in equityHistoryOldestFirst)
            {
                if (point.Equity > peak)
                {
                    peak = point.Equity;
                }

                if (peak > 0)
                {
                    maxDd = Math.Max(maxDd, (peak - point.Equity) / peak);
                }
            }
        }

        var closedSells = trades.Where(t => t.EventType is "Close" or "Sell").ToList();
        decimal winRate = 0m;
        decimal profitFactor = 0m;
        var closedCount = closedSells.Count;

        if (closedCount > 0)
        {
            var winApprox = closedSells.Count(t => t.Message.Contains("PnL=+", StringComparison.OrdinalIgnoreCase));
            var lossApprox = closedCount - winApprox;
            winRate = (decimal)winApprox / closedCount;
            profitFactor = lossApprox == 0 ? (winApprox > 0 ? 99m : 0m) : (decimal)winApprox / lossApprox;
        }

        return new PerformanceSnapshot
        {
            DayPnlPercent = dayPnl,
            MaxDrawdownPercent = maxDd,
            WinRate = winRate,
            ProfitFactor = profitFactor,
            ClosedTrades = closedCount,
            OpenPositions = openPositions
        };
    }

    public static PerformanceSnapshot FromClosedPnls(IReadOnlyList<decimal> pnls, decimal maxDrawdown, int openPositions, decimal dayPnl)
    {
        var wins = pnls.Count(p => p > 0);
        var losses = pnls.Count(p => p <= 0);
        var grossWin = pnls.Where(p => p > 0).Sum();
        var grossLoss = Math.Abs(pnls.Where(p => p <= 0).Sum());

        return new PerformanceSnapshot
        {
            DayPnlPercent = dayPnl,
            MaxDrawdownPercent = maxDrawdown,
            WinRate = pnls.Count == 0 ? 0m : (decimal)wins / pnls.Count,
            ProfitFactor = grossLoss == 0m ? (grossWin > 0 ? 99m : 0m) : grossWin / grossLoss,
            ClosedTrades = pnls.Count,
            OpenPositions = openPositions
        };
    }

}
