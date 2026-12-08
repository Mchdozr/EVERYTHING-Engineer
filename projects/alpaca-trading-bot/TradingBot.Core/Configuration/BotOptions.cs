namespace TradingBot.Core.Configuration;

public sealed class BotOptions
{
    public const string SectionName = "Bot";

    public string ApiKey { get; set; } = string.Empty;
    public string ApiSecret { get; set; } = string.Empty;
    public bool UsePaperTrading { get; set; } = true;
    public string StrategyName { get; set; } = "Donchian";

    public List<string> Watchlist { get; set; } =
    [
        "AAPL", "MSFT", "NVDA", "GOOGL", "AMZN", "META", "TSLA"
    ];

    public int ScanIntervalMinutes { get; set; } = 15;
    public int BarLookback { get; set; } = 250;
    public int FastSmaPeriod { get; set; } = 9;
    public int SlowSmaPeriod { get; set; } = 21;
    public int RsiPeriod { get; set; } = 14;
    public decimal RsiBuyMax { get; set; } = 70m;
    public decimal RsiSellMin { get; set; } = 30m;
    public int AtrPeriod { get; set; } = 14;
    public int DonchianPeriod { get; set; } = 20;
    public int TrendSmaPeriod { get; set; } = 200;
    public int AdxPeriod { get; set; } = 14;
    public decimal MinAdx { get; set; } = 20m;
    public int VolumeAvgPeriod { get; set; } = 20;
    public decimal MinVolumeRatio { get; set; } = 1.2m;
    public decimal ExitMidAtrBuffer { get; set; } = 0.25m;
    public decimal StopAtrMultiplier { get; set; } = 1.5m;
    public decimal TakeProfitAtrMultiplier { get; set; } = 2.5m;
    public decimal MaxPositionPercent { get; set; } = 0.05m;
    public decimal RiskPerTradePercent { get; set; } = 0.01m;
    public int MaxOpenPositions { get; set; } = 3;
    public decimal MaxDailyLossPercent { get; set; } = 0.03m;
    public decimal MaxDrawdownPercent { get; set; } = 0.08m;
    public decimal MaxAtrPriceRatio { get; set; } = 0.06m;
    public decimal MinAtrPriceRatio { get; set; } = 0.008m;
    public int MarketOpenDelayMinutes { get; set; } = 5;
    public int SymbolCooldownMinutes { get; set; } = 60;
    public int MaxConsecutiveLosses { get; set; } = 3;
    public int ConsecutiveLossCooldownMinutes { get; set; } = 240;
    public int MaxHoldHours { get; set; } = 72;
    public int EquitySlopeLookback { get; set; } = 12;
    public int BacktestDays { get; set; } = 90;
    public decimal BacktestSlippageBps { get; set; } = 5m;
    public decimal BacktestCommissionPerShare { get; set; } = 0.005m;
    public bool EnableSelfImprovement { get; set; } = true;
    public int SelfImproveIntervalHours { get; set; } = 12;
    public string DatabasePath { get; set; } = "data/trading.db";

    public IReadOnlyList<string> DistinctWatchlist =>
        Watchlist.Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s.Trim().ToUpperInvariant())
            .Distinct()
            .ToList();
}
