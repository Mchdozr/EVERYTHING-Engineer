namespace TradingBot.Core.Models;

public sealed class BotStateEntry
{
    public bool TradingEnabled { get; set; } = true;
    public decimal PeakEquity { get; set; }
    public string? HaltReason { get; set; }
    public DateTime? LastCycleUtc { get; set; }
    public bool MarketOpen { get; set; }
    public string StrategyName { get; set; } = "Donchian";
}

public sealed class PositionSnapshotEntry
{
    public string Symbol { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    public decimal AvgEntryPrice { get; set; }
    public decimal CurrentPrice { get; set; }
    public decimal UnrealizedPl { get; set; }
    public decimal MarketValue { get; set; }
    public DateTime TimestampUtc { get; set; }
}

public sealed class PerformanceSnapshot
{
    public decimal DayPnlPercent { get; set; }
    public decimal MaxDrawdownPercent { get; set; }
    public decimal WinRate { get; set; }
    public decimal ProfitFactor { get; set; }
    public int ClosedTrades { get; set; }
    public int OpenPositions { get; set; }
}

public sealed class BacktestResultEntry
{
    public long Id { get; set; }
    public DateTime TimestampUtc { get; set; }
    public string StrategyName { get; set; } = string.Empty;
    public int Days { get; set; }
    public decimal TotalReturnPercent { get; set; }
    public decimal MaxDrawdownPercent { get; set; }
    public decimal WinRate { get; set; }
    public decimal ProfitFactor { get; set; }
    public int TradeCount { get; set; }
    public string Message { get; set; } = string.Empty;
}

public sealed class LessonEntry
{
    public long Id { get; set; }
    public DateTime TimestampUtc { get; set; }
    public string Conclusion { get; set; } = string.Empty;
    public string ActionTaken { get; set; } = string.Empty;
    public bool Applied { get; set; }
    public decimal BeforeReturn { get; set; }
    public decimal AfterReturn { get; set; }
    public decimal BeforeProfitFactor { get; set; }
    public decimal AfterProfitFactor { get; set; }
    public int BeforeTrades { get; set; }
    public int AfterTrades { get; set; }
}
