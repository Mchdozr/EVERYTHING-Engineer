namespace TradingBot.Core.Models;

public sealed class TradeLogEntry
{
    public long Id { get; set; }
    public DateTime TimestampUtc { get; set; }
    public string Symbol { get; set; } = string.Empty;
    public string Side { get; set; } = string.Empty;
    public string EventType { get; set; } = string.Empty;
    public decimal? Quantity { get; set; }
    public decimal? Price { get; set; }
    public string? OrderId { get; set; }
    public string Message { get; set; } = string.Empty;
}

public sealed class EquitySnapshotEntry
{
    public long Id { get; set; }
    public DateTime TimestampUtc { get; set; }
    public decimal Equity { get; set; }
    public decimal Cash { get; set; }
    public decimal BuyingPower { get; set; }
}

public sealed class SignalLogEntry
{
    public long Id { get; set; }
    public DateTime TimestampUtc { get; set; }
    public string Symbol { get; set; } = string.Empty;
    public string Side { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public bool Executed { get; set; }
    public string? RejectionReason { get; set; }
}
