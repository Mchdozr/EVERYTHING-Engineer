using Microsoft.Extensions.Options;
using TradingBot.Core.Configuration;
using TradingBot.Core.Models;

namespace TradingBot.Core.Risk;

public sealed class RiskManager(IOptions<BotOptions> options) : IRiskManager
{
    private readonly BotOptions _options = options.Value;
    private readonly Dictionary<string, DateTime> _lastOrderUtc = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _sync = new();
    private int _consecutiveLosses;
    private DateTime? _lossHaltUntilUtc;

    public bool IsTradingHaltedForDay(AccountSnapshot account, decimal dayStartingEquity)
    {
        if (dayStartingEquity <= 0m)
        {
            return false;
        }

        var loss = dayStartingEquity - account.Equity;
        return loss >= dayStartingEquity * _options.MaxDailyLossPercent;
    }

    public bool IsDrawdownHalted(AccountSnapshot account, decimal peakEquity)
    {
        if (peakEquity <= 0m)
        {
            return false;
        }

        return (peakEquity - account.Equity) / peakEquity >= _options.MaxDrawdownPercent;
    }

    public bool IsInMarketOpenDelay(DateTime utcNow)
    {
        var et = ToEastern(utcNow);
        var open = et.Date.AddHours(9).AddMinutes(30);
        var delayEnd = open.AddMinutes(_options.MarketOpenDelayMinutes);
        return et >= open && et < delayEnd;
    }

    public bool IsConsecutiveLossHalt(DateTime utcNow)
    {
        lock (_sync)
        {
            return _lossHaltUntilUtc is not null && utcNow < _lossHaltUntilUtc;
        }
    }

    public RiskDecision EvaluateEntry(RiskEvaluationRequest request)
    {
        var signal = request.Signal;

        if (!request.TradingEnabled)
        {
            return Deny("Kill switch: trading kapalı");
        }

        if (signal.Side != SignalSide.Buy)
        {
            return Deny("Sadece long giriş değerlendirilir");
        }

        if (!request.EquityTrendHealthy)
        {
            return Deny("Equity eğrisi zayıf — yeni giriş yok");
        }

        if (IsConsecutiveLossHalt(request.UtcNow))
        {
            return Deny($"Ardışık {_options.MaxConsecutiveLosses} zarar sonrası cooldown");
        }

        if (IsDrawdownHalted(request.Account, request.PeakEquity))
        {
            return Deny($"Max drawdown %{_options.MaxDrawdownPercent * 100:0} aşıldı");
        }

        if (IsTradingHaltedForDay(request.Account, request.DayStartingEquity))
        {
            return Deny("Günlük max zarar limitine ulaşıldı");
        }

        if (IsInMarketOpenDelay(request.UtcNow))
        {
            return Deny($"Seans açılışının ilk {_options.MarketOpenDelayMinutes} dk trade yok");
        }

        if (request.OpenPositions.Count >= _options.MaxOpenPositions)
        {
            return Deny($"Max açık pozisyon: {_options.MaxOpenPositions}");
        }

        if (request.OpenPositions.Any(p => p.Symbol.Equals(signal.Symbol, StringComparison.OrdinalIgnoreCase)))
        {
            return Deny("Sembolde zaten açık pozisyon var");
        }

        lock (_sync)
        {
            if (_lastOrderUtc.TryGetValue(signal.Symbol, out var last)
                && request.UtcNow - last < TimeSpan.FromMinutes(_options.SymbolCooldownMinutes))
            {
                return Deny("Sembol cooldown aktif");
            }
        }

        if (signal.SuggestedPrice <= 0m || signal.Atr <= 0m)
        {
            return Deny("Geçersiz fiyat/ATR");
        }

        var atrRatio = signal.Atr / signal.SuggestedPrice;
        if (atrRatio > _options.MaxAtrPriceRatio)
        {
            return Deny($"Volatilite yüksek (ATR/price={atrRatio:P1})");
        }

        if (atrRatio < _options.MinAtrPriceRatio)
        {
            return Deny($"Volatilite çok düşük (ATR/price={atrRatio:P1})");
        }

        var stopDistance = signal.Atr * _options.StopAtrMultiplier;
        var rewardDistance = signal.Atr * _options.TakeProfitAtrMultiplier;
        if (stopDistance <= 0m || rewardDistance / stopDistance < 1.2m)
        {
            return Deny("R:R yetersiz");
        }

        var riskBudget = request.Account.Equity * _options.RiskPerTradePercent;
        var quantity = Math.Floor(riskBudget / stopDistance);
        var maxByPercent = Math.Floor((request.Account.Equity * _options.MaxPositionPercent) / signal.SuggestedPrice);
        if (maxByPercent > 0)
        {
            quantity = Math.Min(quantity, maxByPercent);
        }

        if (quantity < 1m)
        {
            return Deny("Pozisyon boyutu 1 hissenin altında");
        }

        var stop = Math.Round(signal.SuggestedPrice - stopDistance, 2);
        var takeProfit = Math.Round(signal.SuggestedPrice + rewardDistance, 2);
        if (stop <= 0m || takeProfit <= signal.SuggestedPrice)
        {
            return Deny("Stop/TP seviyeleri geçersiz");
        }

        return new RiskDecision(true, quantity, stop, takeProfit, "Risk onayı verildi");
    }

    public void RecordOrder(string symbol, DateTime utcNow)
    {
        lock (_sync)
        {
            _lastOrderUtc[symbol] = utcNow;
        }
    }

    public void RecordClosedTrade(decimal pnl, DateTime utcNow)
    {
        lock (_sync)
        {
            if (pnl < 0m)
            {
                _consecutiveLosses++;
                if (_consecutiveLosses >= _options.MaxConsecutiveLosses)
                {
                    _lossHaltUntilUtc = utcNow.AddMinutes(_options.ConsecutiveLossCooldownMinutes);
                    _consecutiveLosses = 0;
                }
            }
            else
            {
                _consecutiveLosses = 0;
            }
        }
    }

    private static RiskDecision Deny(string reason) => new(false, 0m, 0m, 0m, reason);

    private static DateTime ToEastern(DateTime utcNow)
    {
        var utc = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        try
        {
            return TimeZoneInfo.ConvertTimeFromUtc(utc, TimeZoneInfo.FindSystemTimeZoneById("Eastern Standard Time"));
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.ConvertTimeFromUtc(utc, TimeZoneInfo.FindSystemTimeZoneById("America/New_York"));
        }
    }
}
