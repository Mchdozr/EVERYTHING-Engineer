namespace TradingBot.Core.Models;

public sealed record AccountSnapshot(
    decimal Equity,
    decimal Cash,
    decimal BuyingPower,
    decimal LastEquity,
    DateTime TimestampUtc);
