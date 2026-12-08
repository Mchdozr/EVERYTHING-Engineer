using Microsoft.Extensions.Options;
using TradingBot.Core.Configuration;
using TradingBot.Core.Indicators;
using TradingBot.Core.Models;

namespace TradingBot.Core.Strategy;

/// <summary>
/// Donchian breakout on the last completed bar, with SMA trend, ADX and volume filters.
/// </summary>
public sealed class DonchianBreakoutStrategy(IOptions<BotOptions> options) : ITradingStrategy
{
    private readonly BotOptions _options = options.Value;

    public TradeSignal Evaluate(string symbol, IReadOnlyList<BarData> bars)
    {
        var need = Math.Max(_options.TrendSmaPeriod, _options.DonchianPeriod + 3)
                   + Math.Max(_options.AtrPeriod, _options.AdxPeriod * 2);
        if (bars.Count < need)
        {
            return new TradeSignal(symbol, SignalSide.None, 0m, 0m, "Yetersiz bar verisi");
        }

        // Last bar = signal bar (caller should drop incomplete live bar).
        var signalBars = bars;
        var closes = signalBars.Select(b => b.Close).ToList();
        var price = closes[^1];
        var atr = TechnicalIndicators.Atr(signalBars, _options.AtrPeriod);
        var trend = TechnicalIndicators.Sma(closes, _options.TrendSmaPeriod);
        var adx = TechnicalIndicators.Adx(signalBars, _options.AdxPeriod);
        var volAvg = TechnicalIndicators.AverageVolume(signalBars.SkipLast(1).ToList(), _options.VolumeAvgPeriod);
        var channelExclSignal = TechnicalIndicators.Donchian(signalBars, _options.DonchianPeriod, signalBars.Count - 1);
        var channelInclSignal = TechnicalIndicators.Donchian(signalBars, _options.DonchianPeriod, signalBars.Count);

        if (atr is null || trend is null || adx is null || volAvg is null
            || channelExclSignal is null || channelInclSignal is null)
        {
            return new TradeSignal(symbol, SignalSide.None, price, 0m, "Göstergeler hesaplanamadı");
        }

        var volumeOk = signalBars[^1].Volume >= volAvg.Value * _options.MinVolumeRatio;
        var trendOk = price > trend.Value;
        var adxOk = adx.Value >= _options.MinAdx;
        var breakout = price > channelExclSignal.Value.Upper;
        var exitLevel = channelInclSignal.Value.Mid - (atr.Value * _options.ExitMidAtrBuffer);
        var breakdown = price < exitLevel;

        if (breakout && trendOk && adxOk && volumeOk)
        {
            return new TradeSignal(
                symbol,
                SignalSide.Buy,
                price,
                atr.Value,
                $"Donchian{_options.DonchianPeriod} BO ADX={adx:F0} vol×{(decimal)signalBars[^1].Volume / volAvg.Value:F1}");
        }

        if (breakout && (!trendOk || !adxOk || !volumeOk))
        {
            return new TradeSignal(
                symbol,
                SignalSide.None,
                price,
                atr.Value,
                $"Breakout filtrelendi trend={trendOk} adx={adxOk}({adx:F0}) vol={volumeOk}");
        }

        if (breakdown)
        {
            return new TradeSignal(
                symbol,
                SignalSide.Sell,
                price,
                atr.Value,
                $"Donchian exit < mid-ATR buffer ({exitLevel:F2})");
        }

        return new TradeSignal(symbol, SignalSide.None, price, atr.Value, "Sinyal yok");
    }
}
