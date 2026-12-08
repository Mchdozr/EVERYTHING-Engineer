namespace TradingBot.Core.Models;

public enum SignalSide
{
    None = 0,
    Buy = 1,
    Sell = 2
}

public sealed record TradeSignal(
    string Symbol,
    SignalSide Side,
    decimal SuggestedPrice,
    decimal Atr,
    string Reason);
