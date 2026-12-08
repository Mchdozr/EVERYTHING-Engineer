using Microsoft.Extensions.Options;
using TradingBot.Core.Configuration;
using TradingBot.Core.Models;
using TradingBot.Core.Risk;
using TradingBot.Core.Strategy;

namespace TradingBot.Core.Backtest;

public sealed class BacktestEngine(IOptions<BotOptions> options)
{
    private readonly BotOptions _options = options.Value;

    public BacktestResultEntry Run(
        string strategyName,
        ITradingStrategy strategy,
        IRiskManager riskManager,
        IReadOnlyDictionary<string, IReadOnlyList<BarData>> barsBySymbol,
        decimal startingEquity = 100_000m,
        BotOptions? runtime = null)
    {
        var opts = runtime ?? _options;
        var cash = startingEquity;
        var peak = startingEquity;
        var maxDd = 0m;
        var pnls = new List<decimal>();
        var open = new Dictionary<string, SimPosition>(StringComparer.OrdinalIgnoreCase);

        foreach (var (symbol, bars) in barsBySymbol)
        {
            if (bars.Count < 60)
            {
                continue;
            }

            var warmUp = Math.Max(60, opts.TrendSmaPeriod + opts.DonchianPeriod + 5);
            for (var i = warmUp; i < bars.Count - 1; i++)
            {
                var window = bars.Take(i + 1).ToList();
                var bar = bars[i];
                var next = bars[i + 1];
                var ts = bar.TimestampUtc;
                var dayStart = startingEquity;
                var equity = cash + open.Sum(p => p.Value.Qty * (p.Key.Equals(symbol, StringComparison.OrdinalIgnoreCase) ? bar.Close : p.Value.Entry));

                if (open.TryGetValue(symbol, out var pos))
                {
                    if (bar.Low <= pos.Stop)
                    {
                        Close(symbol, pos.Stop, pos, open, ref cash, pnls, riskManager, ts, opts);
                    }
                    else if (bar.High >= pos.TakeProfit)
                    {
                        Close(symbol, pos.TakeProfit, pos, open, ref cash, pnls, riskManager, ts, opts);
                    }
                    else
                    {
                        var signalExit = strategy.Evaluate(symbol, window);
                        if (signalExit.Side == SignalSide.Sell)
                        {
                            Close(symbol, ApplySlippage(next.Open, sell: true, opts), pos, open, ref cash, pnls, riskManager, ts, opts);
                            riskManager.RecordOrder(symbol, ts);
                        }
                    }
                }

                equity = cash + Mark(open, symbol, bar.Close);
                if (equity > peak)
                {
                    peak = equity;
                }

                if (peak > 0)
                {
                    maxDd = Math.Max(maxDd, (peak - equity) / peak);
                }

                if (open.ContainsKey(symbol))
                {
                    continue;
                }

                var signal = strategy.Evaluate(symbol, window);
                if (signal.Side != SignalSide.Buy)
                {
                    continue;
                }

                equity = cash + Mark(open, symbol, bar.Close);
                var account = new AccountSnapshot(equity, cash, cash, equity, ts);
                var positions = open.Select(p => new PositionInfo(
                    p.Key, p.Value.Qty, p.Value.Entry, bar.Close, 0m, p.Value.Qty * bar.Close)).ToList();

                var decision = riskManager.EvaluateEntry(new RiskEvaluationRequest(
                    signal, account, positions, dayStart, peak, true, ts, EquityTrendHealthy: true));

                if (!decision.Allowed)
                {
                    continue;
                }

                var entry = ApplySlippage(next.Open, sell: false, opts);
                var cost = entry * decision.Quantity + opts.BacktestCommissionPerShare * decision.Quantity;
                if (cost > cash)
                {
                    continue;
                }

                cash -= cost;
                open[symbol] = new SimPosition(decision.Quantity, entry, decision.StopPrice, decision.TakeProfitPrice);
                riskManager.RecordOrder(symbol, ts);
            }
        }

        // Flatten leftovers at last close
        foreach (var (symbol, bars) in barsBySymbol)
        {
            if (!open.TryGetValue(symbol, out var pos) || bars.Count == 0)
            {
                continue;
            }

            Close(symbol, ApplySlippage(bars[^1].Close, sell: true, opts), pos, open, ref cash, pnls, riskManager, bars[^1].TimestampUtc, opts);
        }

        var endEquity = cash;
        var totalReturn = startingEquity == 0m ? 0m : (endEquity - startingEquity) / startingEquity;
        var wins = pnls.Count(p => p > 0);
        var grossWin = pnls.Where(p => p > 0).Sum();
        var grossLoss = Math.Abs(pnls.Where(p => p <= 0).Sum());

        return new BacktestResultEntry
        {
            TimestampUtc = DateTime.UtcNow,
            StrategyName = strategyName,
            Days = opts.BacktestDays,
            TotalReturnPercent = totalReturn,
            MaxDrawdownPercent = maxDd,
            WinRate = pnls.Count == 0 ? 0m : (decimal)wins / pnls.Count,
            ProfitFactor = grossLoss == 0m ? (grossWin > 0 ? 99m : 0m) : grossWin / grossLoss,
            TradeCount = pnls.Count,
            Message = $"End equity={endEquity:F2}"
        };
    }

    private static decimal ApplySlippage(decimal price, bool sell, BotOptions opts)
    {
        var slip = opts.BacktestSlippageBps / 10_000m;
        return sell ? price * (1m - slip) : price * (1m + slip);
    }

    private static void Close(
        string symbol,
        decimal fill,
        SimPosition pos,
        Dictionary<string, SimPosition> open,
        ref decimal cash,
        List<decimal> pnls,
        IRiskManager riskManager,
        DateTime ts,
        BotOptions opts)
    {
        open.Remove(symbol);
        var pnl = (fill - pos.Entry) * pos.Qty - opts.BacktestCommissionPerShare * pos.Qty;
        cash += fill * pos.Qty - opts.BacktestCommissionPerShare * pos.Qty;
        pnls.Add(pnl);
        riskManager.RecordClosedTrade(pnl, ts);
    }

    private static decimal Mark(Dictionary<string, SimPosition> open, string symbol, decimal mark) =>
        open.Sum(p => p.Value.Qty * (p.Key.Equals(symbol, StringComparison.OrdinalIgnoreCase) ? mark : p.Value.Entry));

    private sealed record SimPosition(decimal Qty, decimal Entry, decimal Stop, decimal TakeProfit);
}
