using TradingBot.Core.Models;

namespace TradingBot.Core.Risk;

public sealed record RiskDecision(
    bool Allowed,
    decimal Quantity,
    decimal StopPrice,
    decimal TakeProfitPrice,
    string Reason);

public sealed record RiskEvaluationRequest(
    TradeSignal Signal,
    AccountSnapshot Account,
    IReadOnlyList<PositionInfo> OpenPositions,
    decimal DayStartingEquity,
    decimal PeakEquity,
    bool TradingEnabled,
    DateTime UtcNow,
    bool EquityTrendHealthy = true);

public interface IRiskManager
{
    RiskDecision EvaluateEntry(RiskEvaluationRequest request);
    bool IsTradingHaltedForDay(AccountSnapshot account, decimal dayStartingEquity);
    bool IsDrawdownHalted(AccountSnapshot account, decimal peakEquity);
    bool IsInMarketOpenDelay(DateTime utcNow);
    bool IsConsecutiveLossHalt(DateTime utcNow);
    void RecordOrder(string symbol, DateTime utcNow);
    void RecordClosedTrade(decimal pnl, DateTime utcNow);
}
