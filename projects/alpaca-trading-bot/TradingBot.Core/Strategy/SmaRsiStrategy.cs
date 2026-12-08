using Microsoft.Extensions.Options;
using TradingBot.Core.Configuration;
using TradingBot.Core.Indicators;
using TradingBot.Core.Models;

namespace TradingBot.Core.Strategy;

public sealed class SmaRsiStrategy(IOptions<BotOptions> options) : ITradingStrategy
{
    private readonly BotOptions _options = options.Value;

    public TradeSignal Evaluate(string symbol, IReadOnlyList<BarData> bars)
    {
        var minBars = Math.Max(_options.SlowSmaPeriod, Math.Max(_options.RsiPeriod, _options.AtrPeriod)) + 2;
        if (bars.Count < minBars)
        {
            return new TradeSignal(symbol, SignalSide.None, 0m, 0m, "Yetersiz bar verisi");
        }

        var closes = bars.Select(b => b.Close).ToList();
        var closesPrev = closes.Take(closes.Count - 1).ToList();

        var fastNow = TechnicalIndicators.Sma(closes, _options.FastSmaPeriod);
        var slowNow = TechnicalIndicators.Sma(closes, _options.SlowSmaPeriod);
        var fastPrev = TechnicalIndicators.Sma(closesPrev, _options.FastSmaPeriod);
        var slowPrev = TechnicalIndicators.Sma(closesPrev, _options.SlowSmaPeriod);
        var rsi = TechnicalIndicators.Rsi(closes, _options.RsiPeriod);
        var atr = TechnicalIndicators.Atr(bars, _options.AtrPeriod);
        var price = closes[^1];

        if (fastNow is null || slowNow is null || fastPrev is null || slowPrev is null || rsi is null || atr is null)
        {
            return new TradeSignal(symbol, SignalSide.None, price, 0m, "Göstergeler hesaplanamadı");
        }

        var goldenCross = fastPrev <= slowPrev && fastNow > slowNow;
        var deathCross = fastPrev >= slowPrev && fastNow < slowNow;

        if (goldenCross && rsi < _options.RsiBuyMax)
        {
            return new TradeSignal(
                symbol,
                SignalSide.Buy,
                price,
                atr.Value,
                $"SMA{_options.FastSmaPeriod}/{_options.SlowSmaPeriod} golden cross, RSI={rsi:F1}");
        }

        if (deathCross && rsi > _options.RsiSellMin)
        {
            return new TradeSignal(
                symbol,
                SignalSide.Sell,
                price,
                atr.Value,
                $"SMA{_options.FastSmaPeriod}/{_options.SlowSmaPeriod} death cross, RSI={rsi:F1}");
        }

        return new TradeSignal(symbol, SignalSide.None, price, atr.Value, "Sinyal yok");
    }
}
