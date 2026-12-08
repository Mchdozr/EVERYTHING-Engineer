namespace TradingBot.Core.Models;

public sealed record BarData(
    DateTime TimestampUtc,
    decimal Open,
    decimal High,
    decimal Low,
    decimal Close,
    long Volume);
