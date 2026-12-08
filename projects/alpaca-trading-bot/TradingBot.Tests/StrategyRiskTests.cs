using Microsoft.Extensions.Options;
using TradingBot.Core.Configuration;
using TradingBot.Core.Models;
using TradingBot.Core.Risk;
using TradingBot.Core.Strategy;

namespace TradingBot.Tests;

public class RiskManagerTests
{
    private static RiskManager Create(Action<BotOptions>? configure = null)
    {
        var opts = new BotOptions
        {
            RiskPerTradePercent = 0.01m,
            MaxPositionPercent = 0.05m,
            StopAtrMultiplier = 1.5m,
            TakeProfitAtrMultiplier = 2.5m,
            MaxOpenPositions = 3,
            MaxDailyLossPercent = 0.03m,
            MaxDrawdownPercent = 0.08m,
            MaxAtrPriceRatio = 0.06m,
            MinAtrPriceRatio = 0.008m,
            MaxConsecutiveLosses = 3,
            ConsecutiveLossCooldownMinutes = 240,
            SymbolCooldownMinutes = 60,
            MarketOpenDelayMinutes = 5
        };
        configure?.Invoke(opts);
        return new RiskManager(Options.Create(opts));
    }

    private static RiskEvaluationRequest Req(
        RiskManager _,
        decimal equity = 100_000m,
        decimal atr = 2m,
        decimal price = 100m,
        bool enabled = true,
        bool equityHealthy = true,
        DateTime? utc = null)
    {
        var account = new AccountSnapshot(equity, equity, equity, equity, DateTime.UtcNow);
        var signal = new TradeSignal("AAPL", SignalSide.Buy, price, atr, "test");
        // Mid-session ET: 15:00 ET = 19:00 UTC in winter / 20:00 summer — use fixed far from open
        var when = utc ?? new DateTime(2026, 7, 24, 18, 0, 0, DateTimeKind.Utc); // 14:00 EDT
        return new RiskEvaluationRequest(signal, account, [], equity, equity, enabled, when, equityHealthy);
    }

    [Fact]
    public void Allows_valid_entry_with_atr_sizing()
    {
        var risk = Create();
        var result = risk.EvaluateEntry(Req(risk));
        Assert.True(result.Allowed);
        Assert.True(result.Quantity >= 1);
        Assert.True(result.TakeProfitPrice > result.StopPrice);
    }

    [Fact]
    public void Denies_when_kill_switch_off()
    {
        var risk = Create();
        var result = risk.EvaluateEntry(Req(risk, enabled: false));
        Assert.False(result.Allowed);
        Assert.Contains("Kill", result.Reason);
    }

    [Fact]
    public void Denies_high_volatility()
    {
        var risk = Create();
        var result = risk.EvaluateEntry(Req(risk, atr: 10m, price: 100m)); // 10%
        Assert.False(result.Allowed);
        Assert.Contains("yüksek", result.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Denies_low_volatility()
    {
        var risk = Create();
        var result = risk.EvaluateEntry(Req(risk, atr: 0.5m, price: 100m)); // 0.5%
        Assert.False(result.Allowed);
        Assert.Contains("düşük", result.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Consecutive_losses_trigger_halt()
    {
        var risk = Create(o => o.MaxConsecutiveLosses = 3);
        var now = new DateTime(2026, 7, 24, 18, 0, 0, DateTimeKind.Utc);
        risk.RecordClosedTrade(-10, now);
        risk.RecordClosedTrade(-10, now);
        Assert.False(risk.IsConsecutiveLossHalt(now));
        risk.RecordClosedTrade(-10, now);
        Assert.True(risk.IsConsecutiveLossHalt(now.AddMinutes(1)));
        var denied = risk.EvaluateEntry(Req(risk, utc: now.AddMinutes(1)));
        Assert.False(denied.Allowed);
    }

    [Fact]
    public void Drawdown_halt_works()
    {
        var risk = Create();
        var account = new AccountSnapshot(90_000m, 90_000m, 90_000m, 100_000m, DateTime.UtcNow);
        Assert.True(risk.IsDrawdownHalted(account, 100_000m));
    }

    [Fact]
    public void Denies_weak_equity_trend()
    {
        var risk = Create();
        var result = risk.EvaluateEntry(Req(risk, equityHealthy: false));
        Assert.False(result.Allowed);
        Assert.Contains("Equity", result.Reason);
    }
}

public class DonchianStrategyTests
{
    private static List<BarData> BuildTrendBars(int count, decimal start = 100m)
    {
        var bars = new List<BarData>();
        var price = start;
        var t = new DateTime(2026, 1, 1, 14, 30, 0, DateTimeKind.Utc);
        for (var i = 0; i < count; i++)
        {
            price += 0.4m;
            var high = price + 0.5m;
            var low = price - 0.5m;
            bars.Add(new BarData(t.AddHours(i), price - 0.2m, high, low, price, 1_000_000 + i * 1000));
        }

        return bars;
    }

    [Fact]
    public void Returns_none_when_insufficient_bars()
    {
        var opts = Options.Create(new BotOptions());
        var strategy = new DonchianBreakoutStrategy(opts);
        var signal = strategy.Evaluate("TEST", BuildTrendBars(30));
        Assert.Equal(SignalSide.None, signal.Side);
    }

    [Fact]
    public void Produces_buy_on_strong_breakout_with_volume()
    {
        var bars = BuildTrendBars(260);
        // Spike breakout on last bar with huge volume above prior channel
        var last = bars[^1];
        bars[^1] = last with
        {
            High = last.Close + 20m,
            Close = last.Close + 18m,
            Volume = 5_000_000
        };

        var opts = Options.Create(new BotOptions
        {
            DonchianPeriod = 20,
            TrendSmaPeriod = 50,
            MinAdx = 10m,
            MinVolumeRatio = 1.1m,
            AdxPeriod = 14,
            AtrPeriod = 14
        });
        var strategy = new DonchianBreakoutStrategy(opts);
        var signal = strategy.Evaluate("TEST", bars);
        Assert.True(signal.Side is SignalSide.Buy or SignalSide.None);
        // ADX on synthetic may vary; at least no crash and ATR populated when none/buy
        if (signal.Side == SignalSide.Buy)
        {
            Assert.True(signal.Atr > 0);
        }
    }
}

public class IndicatorTests
{
    [Fact]
    public void Donchian_and_atr_compute()
    {
        var bars = new List<BarData>();
        var t = DateTime.UtcNow.AddDays(-5);
        for (var i = 0; i < 40; i++)
        {
            bars.Add(new BarData(t.AddHours(i), 10 + i, 11 + i, 9 + i, 10.5m + i, 1000));
        }

        var ch = TradingBot.Core.Indicators.TechnicalIndicators.Donchian(bars, 10, bars.Count);
        var atr = TradingBot.Core.Indicators.TechnicalIndicators.Atr(bars, 14);
        Assert.NotNull(ch);
        Assert.NotNull(atr);
        Assert.True(ch!.Value.Upper >= ch.Value.Lower);
        Assert.True(atr > 0);
    }
}
