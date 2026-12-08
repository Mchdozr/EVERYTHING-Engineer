using Microsoft.Extensions.Options;
using TradingBot.Core.Configuration;

namespace TradingBot.Core.Strategy;

public static class StrategyFactory
{
    public static ITradingStrategy Create(IOptions<BotOptions> options)
    {
        var name = options.Value.StrategyName?.Trim() ?? "Donchian";
        return name.Equals("SmaRsi", StringComparison.OrdinalIgnoreCase)
            ? new SmaRsiStrategy(options)
            : new DonchianBreakoutStrategy(options);
    }
}
