namespace TradingBot.Core.Models;

public sealed record PositionInfo(
    string Symbol,
    decimal Quantity,
    decimal AvgEntryPrice,
    decimal CurrentPrice,
    decimal UnrealizedPl,
    decimal MarketValue);
