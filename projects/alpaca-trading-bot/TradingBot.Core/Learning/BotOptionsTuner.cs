using System.Text.Json;
using TradingBot.Core.Configuration;

namespace TradingBot.Core.Learning;

public static class BotOptionsTuner
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };

    public static BotOptions Clone(BotOptions source) =>
        JsonSerializer.Deserialize<BotOptions>(JsonSerializer.Serialize(source, JsonOptions), JsonOptions)
        ?? new BotOptions();

    public static void CopyTunables(BotOptions from, BotOptions to)
    {
        to.DonchianPeriod = from.DonchianPeriod;
        to.MinAdx = from.MinAdx;
        to.MinVolumeRatio = from.MinVolumeRatio;
        to.StopAtrMultiplier = from.StopAtrMultiplier;
        to.TakeProfitAtrMultiplier = from.TakeProfitAtrMultiplier;
        to.ExitMidAtrBuffer = from.ExitMidAtrBuffer;
        to.RiskPerTradePercent = from.RiskPerTradePercent;
        to.MaxOpenPositions = from.MaxOpenPositions;
        to.SymbolCooldownMinutes = from.SymbolCooldownMinutes;
        to.MaxConsecutiveLosses = from.MaxConsecutiveLosses;
        to.MaxHoldHours = from.MaxHoldHours;
        to.MinAtrPriceRatio = from.MinAtrPriceRatio;
        to.MaxAtrPriceRatio = from.MaxAtrPriceRatio;
    }

    public static string SerializeTunables(BotOptions options) =>
        JsonSerializer.Serialize(Capture(options), JsonOptions);

    public static void ApplyTunablesJson(BotOptions target, string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return;
        }

        var t = JsonSerializer.Deserialize<TunableSnapshot>(json, JsonOptions);
        if (t is null)
        {
            return;
        }

        target.DonchianPeriod = t.DonchianPeriod;
        target.MinAdx = t.MinAdx;
        target.MinVolumeRatio = t.MinVolumeRatio;
        target.StopAtrMultiplier = t.StopAtrMultiplier;
        target.TakeProfitAtrMultiplier = t.TakeProfitAtrMultiplier;
        target.ExitMidAtrBuffer = t.ExitMidAtrBuffer;
        target.RiskPerTradePercent = t.RiskPerTradePercent;
        target.MaxOpenPositions = t.MaxOpenPositions;
        target.SymbolCooldownMinutes = t.SymbolCooldownMinutes;
        target.MaxConsecutiveLosses = t.MaxConsecutiveLosses;
        target.MaxHoldHours = t.MaxHoldHours;
        target.MinAtrPriceRatio = t.MinAtrPriceRatio;
        target.MaxAtrPriceRatio = t.MaxAtrPriceRatio;
    }

    public static TunableSnapshot Capture(BotOptions o) => new(
        o.DonchianPeriod,
        o.MinAdx,
        o.MinVolumeRatio,
        o.StopAtrMultiplier,
        o.TakeProfitAtrMultiplier,
        o.ExitMidAtrBuffer,
        o.RiskPerTradePercent,
        o.MaxOpenPositions,
        o.SymbolCooldownMinutes,
        o.MaxConsecutiveLosses,
        o.MaxHoldHours,
        o.MinAtrPriceRatio,
        o.MaxAtrPriceRatio);

    public sealed record TunableSnapshot(
        int DonchianPeriod,
        decimal MinAdx,
        decimal MinVolumeRatio,
        decimal StopAtrMultiplier,
        decimal TakeProfitAtrMultiplier,
        decimal ExitMidAtrBuffer,
        decimal RiskPerTradePercent,
        int MaxOpenPositions,
        int SymbolCooldownMinutes,
        int MaxConsecutiveLosses,
        int MaxHoldHours,
        decimal MinAtrPriceRatio,
        decimal MaxAtrPriceRatio);
}
