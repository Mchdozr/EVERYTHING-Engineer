using TradingBot.Core.Models;

namespace TradingBot.Core.Strategy;

public interface ITradingStrategy
{
    TradeSignal Evaluate(string symbol, IReadOnlyList<BarData> bars);
}
