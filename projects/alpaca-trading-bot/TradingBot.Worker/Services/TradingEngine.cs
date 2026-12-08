using Microsoft.Extensions.Options;
using TradingBot.Core.Abstractions;
using TradingBot.Core.Backtest;
using TradingBot.Core.Configuration;
using TradingBot.Core.Data;
using TradingBot.Core.Learning;
using TradingBot.Core.Models;
using TradingBot.Core.Risk;
using TradingBot.Core.Strategy;

namespace TradingBot.Worker.Services;

public sealed class TradingEngine(
    IBrokerClient broker,
    ITradingStrategy strategy,
    IRiskManager riskManager,
    ITradeLogStore store,
    BacktestEngine backtestEngine,
    SelfImprovementEngine selfImprovement,
    IOptions<BotOptions> options,
    ILogger<TradingEngine> logger) : BackgroundService
{
    private readonly BotOptions _options = options.Value;
    private readonly Dictionary<string, DateTime> _entryTimesUtc = new(StringComparer.OrdinalIgnoreCase);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await store.InitializeAsync(stoppingToken);
        await LoadTuningsAsync(stoppingToken);

        var watchlist = _options.DistinctWatchlist;
        logger.LogInformation(
            "TradingEngine started. Paper={Paper}, Strategy={Strategy}, Watchlist={Count}, SelfImprove={Improve}",
            _options.UsePaperTrading,
            _options.StrategyName,
            watchlist.Count,
            _options.EnableSelfImprovement);

        // İlk açılışta / uzun süredir öğrenilmediyse backtest+iyileştirme iste.
        await MaybeScheduleSelfImproveAsync(force: true, stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (await store.ConsumeBacktestRequestAsync(stoppingToken))
                {
                    await RunBacktestAsync(stoppingToken);
                }

                await MaybeScheduleSelfImproveAsync(force: false, stoppingToken);
                await RunCycleAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Tarama döngüsü hata verdi");
                await store.LogTradeAsync(new TradeLogEntry
                {
                    TimestampUtc = DateTime.UtcNow,
                    Symbol = "-",
                    Side = "-",
                    EventType = "Error",
                    Message = ex.Message
                }, stoppingToken);
            }

            await Task.Delay(TimeSpan.FromMinutes(Math.Max(1, _options.ScanIntervalMinutes)), stoppingToken);
        }
    }

    private async Task LoadTuningsAsync(CancellationToken cancellationToken)
    {
        var json = await store.GetTuningsJsonAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(json))
        {
            return;
        }

        BotOptionsTuner.ApplyTunablesJson(_options, json);
        logger.LogInformation("Kayıtlı self-tune parametreleri yüklendi");
    }

    private async Task MaybeScheduleSelfImproveAsync(bool force, CancellationToken cancellationToken)
    {
        if (!_options.EnableSelfImprovement)
        {
            return;
        }

        var last = await store.GetLatestLessonUtcAsync(cancellationToken);
        var due = last is null
                  || DateTime.UtcNow - last.Value >= TimeSpan.FromHours(Math.Max(1, _options.SelfImproveIntervalHours));
        if (!force && !due)
        {
            return;
        }

        // Piyasa açıkken canlı taramayı bozmamak için sadece kapalıyken otomatik tetikle (force hariç).
        if (!force)
        {
            try
            {
                if (await broker.IsMarketOpenAsync(cancellationToken))
                {
                    return;
                }
            }
            catch
            {
                // ignore — yine de iste
            }
        }

        await store.RequestBacktestAsync(cancellationToken);
        logger.LogInformation("Self-improve için backtest planlandı (force={Force})", force);
    }

    private async Task RunCycleAsync(CancellationToken cancellationToken)
    {
        if (!_options.UsePaperTrading)
        {
            logger.LogCritical("Canlı trading engellendi. Bot duruyor.");
            return;
        }

        var watchlist = _options.DistinctWatchlist;
        var marketOpen = await broker.IsMarketOpenAsync(cancellationToken);
        var account = await broker.GetAccountAsync(cancellationToken);
        var positions = await broker.GetPositionsAsync(cancellationToken);
        var state = await store.GetBotStateAsync(cancellationToken);
        var equityHistory = (await store.GetRecentEquityAsync(_options.EquitySlopeLookback, cancellationToken))
            .Reverse()
            .ToList();
        var equityHealthy = IsEquityTrendHealthy(equityHistory);

        var peak = Math.Max(state.PeakEquity, account.Equity);
        if (peak <= 0m)
        {
            peak = account.Equity;
        }

        string? haltReason = null;
        if (riskManager.IsDrawdownHalted(account, peak))
        {
            haltReason = $"Max drawdown %{_options.MaxDrawdownPercent * 100:0}";
            if (state.TradingEnabled)
            {
                await store.SetTradingEnabledAsync(false, haltReason, cancellationToken);
                state = await store.GetBotStateAsync(cancellationToken);
            }
        }

        await store.LogEquityAsync(new EquitySnapshotEntry
        {
            TimestampUtc = DateTime.UtcNow,
            Equity = account.Equity,
            Cash = account.Cash,
            BuyingPower = account.BuyingPower
        }, cancellationToken);

        await store.ReplacePositionsAsync(
            positions.Select(p => new PositionSnapshotEntry
            {
                Symbol = p.Symbol,
                Quantity = p.Quantity,
                AvgEntryPrice = p.AvgEntryPrice,
                CurrentPrice = p.CurrentPrice,
                UnrealizedPl = p.UnrealizedPl,
                MarketValue = p.MarketValue,
                TimestampUtc = DateTime.UtcNow
            }).ToList(),
            cancellationToken);

        SyncEntryTimes(positions);

        await store.UpdateBotCycleAsync(
            DateTime.UtcNow,
            marketOpen,
            _options.StrategyName,
            peak,
            haltReason,
            cancellationToken);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await store.SetDayStartEquityAsync(today, account.Equity, cancellationToken);
        var dayStart = await store.GetDayStartEquityAsync(today, cancellationToken) ?? account.Equity;

        if (!marketOpen)
        {
            logger.LogInformation("Piyasa kapalı — equity/pozisyon kaydedildi");
            return;
        }

        if (!state.TradingEnabled)
        {
            logger.LogWarning("Kill switch OFF — yeni işlem yok ({Reason})", state.HaltReason ?? "manual");
            return;
        }

        if (riskManager.IsTradingHaltedForDay(account, dayStart)
            || riskManager.IsDrawdownHalted(account, peak)
            || riskManager.IsConsecutiveLossHalt(DateTime.UtcNow))
        {
            logger.LogWarning("Risk halt — yeni giriş yok");
            return;
        }

        await ManageExitsAsync(positions, dropIncompleteBar: true, cancellationToken);
        positions = await broker.GetPositionsAsync(cancellationToken);

        foreach (var symbol in watchlist)
        {
            try
            {
                await EvaluateSymbolAsync(
                    symbol, account, positions, dayStart, peak, state.TradingEnabled, equityHealthy, cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Sembol işlenemedi: {Symbol}", symbol);
                await store.LogTradeAsync(new TradeLogEntry
                {
                    TimestampUtc = DateTime.UtcNow,
                    Symbol = symbol,
                    Side = "-",
                    EventType = "Error",
                    Message = ex.Message
                }, cancellationToken);
            }

            positions = await broker.GetPositionsAsync(cancellationToken);
            account = await broker.GetAccountAsync(cancellationToken);
        }
    }

    private async Task ManageExitsAsync(
        IReadOnlyList<PositionInfo> positions,
        bool dropIncompleteBar,
        CancellationToken cancellationToken)
    {
        var watchlist = _options.DistinctWatchlist;
        foreach (var position in positions)
        {
            if (!watchlist.Contains(position.Symbol, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            var forceTimeExit = false;
            if (_entryTimesUtc.TryGetValue(position.Symbol, out var entered)
                && DateTime.UtcNow - entered > TimeSpan.FromHours(_options.MaxHoldHours))
            {
                forceTimeExit = true;
            }

            var bars = await broker.GetHourlyBarsAsync(position.Symbol, _options.BarLookback, cancellationToken);
            bars = PrepareBars(bars, dropIncompleteBar);
            var signal = strategy.Evaluate(position.Symbol, bars);

            if (!forceTimeExit && signal.Side != SignalSide.Sell)
            {
                continue;
            }

            try
            {
                var orderId = await broker.ClosePositionAsync(position.Symbol, cancellationToken);
                var pnl = position.UnrealizedPl;
                riskManager.RecordClosedTrade(pnl, DateTime.UtcNow);
                _entryTimesUtc.Remove(position.Symbol);

                await store.LogTradeAsync(new TradeLogEntry
                {
                    TimestampUtc = DateTime.UtcNow,
                    Symbol = position.Symbol,
                    Side = "Sell",
                    EventType = "Close",
                    Quantity = position.Quantity,
                    Price = position.CurrentPrice,
                    OrderId = orderId,
                    Message = $"{(forceTimeExit ? $"MaxHold {_options.MaxHoldHours}h | " : "")}{signal.Reason} | PnL={(pnl >= 0 ? "+" : "")}{pnl:F2}"
                }, cancellationToken);

                riskManager.RecordOrder(position.Symbol, DateTime.UtcNow);
                logger.LogInformation("Pozisyon kapatıldı: {Symbol}", position.Symbol);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Pozisyon kapatılamadı: {Symbol}", position.Symbol);
            }
        }
    }

    private async Task EvaluateSymbolAsync(
        string symbol,
        AccountSnapshot account,
        IReadOnlyList<PositionInfo> positions,
        decimal dayStartEquity,
        decimal peakEquity,
        bool tradingEnabled,
        bool equityHealthy,
        CancellationToken cancellationToken)
    {
        var bars = await broker.GetHourlyBarsAsync(symbol, _options.BarLookback, cancellationToken);
        bars = PrepareBars(bars, dropIncompleteBar: true);
        var signal = strategy.Evaluate(symbol, bars);

        if (signal.Side == SignalSide.None)
        {
            return;
        }

        if (signal.Side == SignalSide.Sell)
        {
            await store.LogSignalAsync(new SignalLogEntry
            {
                TimestampUtc = DateTime.UtcNow,
                Symbol = symbol,
                Side = signal.Side.ToString(),
                Reason = signal.Reason,
                Executed = false,
                RejectionReason = "Sell yalnızca açık pozisyonda"
            }, cancellationToken);
            return;
        }

        var decision = riskManager.EvaluateEntry(new RiskEvaluationRequest(
            signal, account, positions, dayStartEquity, peakEquity, tradingEnabled, DateTime.UtcNow, equityHealthy));

        await store.LogSignalAsync(new SignalLogEntry
        {
            TimestampUtc = DateTime.UtcNow,
            Symbol = symbol,
            Side = signal.Side.ToString(),
            Reason = signal.Reason,
            Executed = decision.Allowed,
            RejectionReason = decision.Allowed ? null : decision.Reason
        }, cancellationToken);

        if (!decision.Allowed)
        {
            logger.LogInformation("Sinyal reddedildi {Symbol}: {Reason}", symbol, decision.Reason);
            return;
        }

        try
        {
            var orderId = await broker.SubmitBracketBuyAsync(
                symbol, decision.Quantity, decision.StopPrice, decision.TakeProfitPrice, cancellationToken);

            riskManager.RecordOrder(symbol, DateTime.UtcNow);
            _entryTimesUtc[symbol] = DateTime.UtcNow;

            await store.LogTradeAsync(new TradeLogEntry
            {
                TimestampUtc = DateTime.UtcNow,
                Symbol = symbol,
                Side = "Buy",
                EventType = "BracketEntry",
                Quantity = decision.Quantity,
                Price = signal.SuggestedPrice,
                OrderId = orderId,
                Message = $"{signal.Reason} | SL={decision.StopPrice} TP={decision.TakeProfitPrice}"
            }, cancellationToken);

            logger.LogInformation("Alım emri: {Symbol} qty={Qty}", symbol, decision.Quantity);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Emir hatası: {Symbol}", symbol);
            await store.LogTradeAsync(new TradeLogEntry
            {
                TimestampUtc = DateTime.UtcNow,
                Symbol = symbol,
                Side = "Buy",
                EventType = "Error",
                Quantity = decision.Quantity,
                Price = signal.SuggestedPrice,
                Message = ex.Message
            }, cancellationToken);
        }
    }

    private async Task RunBacktestAsync(CancellationToken cancellationToken)
    {
        logger.LogInformation("Backtest başlıyor ({Days} gün)", _options.BacktestDays);
        var map = new Dictionary<string, IReadOnlyList<BarData>>(StringComparer.OrdinalIgnoreCase);

        foreach (var symbol in _options.DistinctWatchlist)
        {
            try
            {
                map[symbol] = await broker.GetHourlyBarsForDaysAsync(symbol, _options.BacktestDays, cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Backtest bar alınamadı: {Symbol}", symbol);
            }
        }

        var btStrategy = StrategyFactory.Create(options);
        var btRisk = new RiskManager(options);
        var result = backtestEngine.Run(_options.StrategyName, btStrategy, btRisk, map, runtime: _options);
        await store.SaveBacktestResultAsync(result, cancellationToken);
        logger.LogInformation(
            "Backtest bitti: return={Ret:P2} DD={Dd:P2} trades={Trades}",
            result.TotalReturnPercent,
            result.MaxDrawdownPercent,
            result.TradeCount);

        if (!_options.EnableSelfImprovement || map.Count == 0)
        {
            return;
        }

        try
        {
            var lesson = selfImprovement.Improve(result, map);
            await store.SaveLessonAsync(lesson, cancellationToken);
            if (lesson.Applied)
            {
                await store.SaveTuningsAsync(BotOptionsTuner.SerializeTunables(_options), cancellationToken);
                var improvedStrategy = StrategyFactory.Create(options);
                var improvedRisk = new RiskManager(options);
                var improved = backtestEngine.Run(_options.StrategyName, improvedStrategy, improvedRisk, map, runtime: _options);
                improved.Message = $"Self-tuned. {improved.Message}";
                await store.SaveBacktestResultAsync(improved, cancellationToken);
            }

            logger.LogInformation(
                "Self-improve: applied={Applied} {Before:P2}->{After:P2} | {Conclusion}",
                lesson.Applied,
                lesson.BeforeReturn,
                lesson.AfterReturn,
                lesson.Conclusion);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Self-improve başarısız");
        }
    }

    private static IReadOnlyList<BarData> PrepareBars(IReadOnlyList<BarData> bars, bool dropIncompleteBar)
    {
        if (!dropIncompleteBar || bars.Count < 3)
        {
            return bars;
        }

        return bars.Take(bars.Count - 1).ToList();
    }

    private void SyncEntryTimes(IReadOnlyList<PositionInfo> positions)
    {
        var open = positions.Select(p => p.Symbol).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var key in _entryTimesUtc.Keys.Where(k => !open.Contains(k)).ToList())
        {
            _entryTimesUtc.Remove(key);
        }

        foreach (var p in positions)
        {
            _entryTimesUtc.TryAdd(p.Symbol, DateTime.UtcNow);
        }
    }

    private bool IsEquityTrendHealthy(IReadOnlyList<EquitySnapshotEntry> oldestFirst)
    {
        if (oldestFirst.Count < Math.Max(4, _options.EquitySlopeLookback / 2))
        {
            return true;
        }

        var first = oldestFirst.Take(oldestFirst.Count / 2).Average(e => e.Equity);
        var second = oldestFirst.Skip(oldestFirst.Count / 2).Average(e => e.Equity);
        if (first <= 0)
        {
            return true;
        }

        // Allow mild noise; block only clear downtrend > 1.5%
        return (second - first) / first >= -0.015m;
    }
}
