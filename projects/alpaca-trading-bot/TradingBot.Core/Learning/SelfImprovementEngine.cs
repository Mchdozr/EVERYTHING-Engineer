using Microsoft.Extensions.Options;
using TradingBot.Core.Backtest;
using TradingBot.Core.Configuration;
using TradingBot.Core.Models;
using TradingBot.Core.Risk;
using TradingBot.Core.Strategy;

namespace TradingBot.Core.Learning;

public sealed class SelfImprovementEngine(IOptions<BotOptions> options, BacktestEngine backtestEngine)
{
    private readonly BotOptions _live = options.Value;

    public LessonEntry Improve(
        BacktestResultEntry baseline,
        IReadOnlyDictionary<string, IReadOnlyList<BarData>> barsBySymbol)
    {
        var conclusion = Diagnose(baseline);
        var candidates = BuildCandidates(_live, baseline).ToList();
        var baselineScore = Score(baseline);

        BacktestResultEntry? bestResult = baseline;
        BotOptions? bestOpts = null;
        var bestScore = baselineScore;
        var bestLabel = "değişiklik yok";

        foreach (var (label, candidate) in candidates)
        {
            Clamp(candidate);
            var strategy = StrategyFactory.Create(Options.Create(candidate));
            var risk = new RiskManager(Options.Create(candidate));
            var result = backtestEngine.Run(candidate.StrategyName, strategy, risk, barsBySymbol, runtime: candidate);
            var score = Score(result);
            if (score <= bestScore)
            {
                continue;
            }

            // Don't accept huge DD regressions even if return rises a bit.
            if (result.MaxDrawdownPercent > baseline.MaxDrawdownPercent + 0.01m
                && result.TotalReturnPercent < baseline.TotalReturnPercent + 0.005m)
            {
                continue;
            }

            bestScore = score;
            bestResult = result;
            bestOpts = candidate;
            bestLabel = label;
        }

        var applied = bestOpts is not null;
        if (applied)
        {
            BotOptionsTuner.CopyTunables(bestOpts!, _live);
        }

        return new LessonEntry
        {
            TimestampUtc = DateTime.UtcNow,
            Conclusion = conclusion,
            ActionTaken = applied
                ? $"Uygulandı: {bestLabel}. Params={BotOptionsTuner.SerializeTunables(_live)}"
                : $"Aday denendi ama skor artmadı. En iyi deneme: {bestLabel}",
            Applied = applied,
            BeforeReturn = baseline.TotalReturnPercent,
            AfterReturn = bestResult!.TotalReturnPercent,
            BeforeProfitFactor = baseline.ProfitFactor,
            AfterProfitFactor = bestResult.ProfitFactor,
            BeforeTrades = baseline.TradeCount,
            AfterTrades = bestResult.TradeCount
        };
    }

    private static string Diagnose(BacktestResultEntry b)
    {
        if (b.TradeCount < 5)
        {
            return $"Az işlem ({b.TradeCount}): filtreler sıkı — girişleri gevşetmeyi dene.";
        }

        if (b.ProfitFactor < 1m && b.WinRate < 0.4m)
        {
            return $"Zarar eğilimi (PF={b.ProfitFactor:0.00}, WR={b.WinRate:P0}): giriş kalitesi / R:R iyileştir.";
        }

        if (b.TotalReturnPercent < 0m)
        {
            return $"Negatif getiri ({b.TotalReturnPercent:P2}): stop/TP ve volume/ADX ayarını dene.";
        }

        if (b.MaxDrawdownPercent > 0.03m)
        {
            return $"DD yüksek ({b.MaxDrawdownPercent:P2}): risk ve stop sıkılaştır.";
        }

        return $"Nötr/pozitif (ret={b.TotalReturnPercent:P2}, PF={b.ProfitFactor:0.00}): küçük ince ayar dene.";
    }

    private static IEnumerable<(string Label, BotOptions Opts)> BuildCandidates(BotOptions live, BacktestResultEntry baseline)
    {
        BotOptions Fork(Action<BotOptions> mutate)
        {
            var c = BotOptionsTuner.Clone(live);
            mutate(c);
            return c;
        }

        if (baseline.TradeCount < 5)
        {
            yield return ("gevşet-filtre", Fork(o =>
            {
                o.MinAdx = Math.Max(12m, o.MinAdx - 4m);
                o.MinVolumeRatio = Math.Max(1.0m, o.MinVolumeRatio - 0.15m);
                o.DonchianPeriod = Math.Max(12, o.DonchianPeriod - 4);
            }));
            yield return ("daha-kısa-donchian", Fork(o => o.DonchianPeriod = Math.Max(10, o.DonchianPeriod - 6)));
        }
        else
        {
            yield return ("sıkı-giriş", Fork(o =>
            {
                o.MinAdx = Math.Min(30m, o.MinAdx + 3m);
                o.MinVolumeRatio = Math.Min(1.6m, o.MinVolumeRatio + 0.1m);
            }));
        }

        if (baseline.ProfitFactor < 1m || baseline.WinRate < 0.4m)
        {
            yield return ("geniş-TP", Fork(o => o.TakeProfitAtrMultiplier = Math.Min(3.5m, o.TakeProfitAtrMultiplier + 0.4m)));
            yield return ("sıkı-SL", Fork(o => o.StopAtrMultiplier = Math.Max(1.1m, o.StopAtrMultiplier - 0.2m)));
            yield return ("RR-iyileştir", Fork(o =>
            {
                o.StopAtrMultiplier = Math.Max(1.2m, o.StopAtrMultiplier - 0.1m);
                o.TakeProfitAtrMultiplier = Math.Min(3.5m, o.TakeProfitAtrMultiplier + 0.3m);
            }));
            yield return ("cooldown+", Fork(o => o.SymbolCooldownMinutes = Math.Min(180, o.SymbolCooldownMinutes + 30)));
        }

        if (baseline.TotalReturnPercent < 0m)
        {
            yield return ("risk-düşür", Fork(o => o.RiskPerTradePercent = Math.Max(0.005m, o.RiskPerTradePercent * 0.75m)));
            yield return ("max-pos-2", Fork(o => o.MaxOpenPositions = Math.Max(1, Math.Min(2, o.MaxOpenPositions))));
        }

        if (baseline.MaxDrawdownPercent > 0.02m)
        {
            yield return ("dd-kontrol", Fork(o =>
            {
                o.RiskPerTradePercent = Math.Max(0.005m, o.RiskPerTradePercent * 0.8m);
                o.StopAtrMultiplier = Math.Max(1.1m, o.StopAtrMultiplier - 0.15m);
            }));
        }

        // Always try a mild exploration around current.
        yield return ("donchian-18", Fork(o => o.DonchianPeriod = 18));
        yield return ("donchian-24", Fork(o => o.DonchianPeriod = 24));
        yield return ("adx-22", Fork(o => o.MinAdx = 22m));
    }

    private static void Clamp(BotOptions o)
    {
        o.DonchianPeriod = Math.Clamp(o.DonchianPeriod, 10, 40);
        o.MinAdx = Math.Clamp(o.MinAdx, 10m, 35m);
        o.MinVolumeRatio = Math.Clamp(o.MinVolumeRatio, 0.9m, 1.8m);
        o.StopAtrMultiplier = Math.Clamp(o.StopAtrMultiplier, 1.0m, 2.5m);
        o.TakeProfitAtrMultiplier = Math.Clamp(o.TakeProfitAtrMultiplier, 1.5m, 4.0m);
        o.ExitMidAtrBuffer = Math.Clamp(o.ExitMidAtrBuffer, 0.05m, 0.8m);
        o.RiskPerTradePercent = Math.Clamp(o.RiskPerTradePercent, 0.004m, 0.015m);
        o.MaxOpenPositions = Math.Clamp(o.MaxOpenPositions, 1, 4);
        o.SymbolCooldownMinutes = Math.Clamp(o.SymbolCooldownMinutes, 15, 240);
        o.MaxConsecutiveLosses = Math.Clamp(o.MaxConsecutiveLosses, 2, 5);
        o.MaxHoldHours = Math.Clamp(o.MaxHoldHours, 24, 120);
        if (o.TakeProfitAtrMultiplier < o.StopAtrMultiplier + 0.3m)
        {
            o.TakeProfitAtrMultiplier = o.StopAtrMultiplier + 0.5m;
        }
    }

    private static decimal Score(BacktestResultEntry r)
    {
        var tradePenalty = r.TradeCount < 3 ? -0.02m : (r.TradeCount < 5 ? -0.005m : 0m);
        var pfBonus = Math.Clamp(r.ProfitFactor - 1m, -1m, 2m) * 0.01m;
        return r.TotalReturnPercent - (r.MaxDrawdownPercent * 0.5m) + pfBonus + tradePenalty;
    }
}
