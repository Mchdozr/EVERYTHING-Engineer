using Alpaca.Markets;
using Microsoft.Extensions.Options;
using TradingBot.Core.Abstractions;
using TradingBot.Core.Configuration;
using TradingBot.Core.Models;

namespace TradingBot.Worker.Services;

public sealed class AlpacaBrokerClient : IBrokerClient, IDisposable
{
    private readonly IAlpacaTradingClient _tradingClient;
    private readonly IAlpacaDataClient _dataClient;
    private readonly BotOptions _options;

    public AlpacaBrokerClient(IOptions<BotOptions> options)
    {
        _options = options.Value;

        if (!_options.UsePaperTrading)
        {
            throw new InvalidOperationException(
                "Canlı trading kapalı. Paper modunda çalışın (Bot:UsePaperTrading=true).");
        }

        if (string.IsNullOrWhiteSpace(_options.ApiKey) || string.IsNullOrWhiteSpace(_options.ApiSecret))
        {
            throw new InvalidOperationException(
                "Alpaca API Key/Secret eksik. User Secrets veya ortam değişkeni ile ayarlayın.");
        }

        var secretKey = new SecretKey(_options.ApiKey, _options.ApiSecret);
        _tradingClient = Alpaca.Markets.Environments.Paper.GetAlpacaTradingClient(secretKey);
        _dataClient = Alpaca.Markets.Environments.Paper.GetAlpacaDataClient(secretKey);
    }

    public async Task<AccountSnapshot> GetAccountAsync(CancellationToken cancellationToken)
    {
        var account = await _tradingClient.GetAccountAsync(cancellationToken);
        return new AccountSnapshot(
            account.Equity ?? 0m,
            account.TradableCash,
            account.BuyingPower ?? 0m,
            account.LastEquity,
            DateTime.UtcNow);
    }

    public async Task<IReadOnlyList<PositionInfo>> GetPositionsAsync(CancellationToken cancellationToken)
    {
        var positions = await _tradingClient.ListPositionsAsync(cancellationToken);
        return positions
            .Select(p => new PositionInfo(
                p.Symbol,
                p.Quantity,
                p.AverageEntryPrice,
                p.AssetCurrentPrice ?? p.AverageEntryPrice,
                p.UnrealizedProfitLoss ?? 0m,
                p.MarketValue ?? 0m))
            .ToList();
    }

    public Task<IReadOnlyList<BarData>> GetHourlyBarsAsync(
        string symbol,
        int lookback,
        CancellationToken cancellationToken)
    {
        // Free IEX feed: avoid "recent SIP" window by ending ~20 min ago.
        var end = DateTime.UtcNow.AddMinutes(-20);
        var start = end.AddHours(-(lookback + 72));
        return FetchHourlyBarsAsync(symbol, start, end, lookback, cancellationToken);
    }

    public Task<IReadOnlyList<BarData>> GetHourlyBarsForDaysAsync(
        string symbol,
        int days,
        CancellationToken cancellationToken)
    {
        var end = DateTime.UtcNow.AddMinutes(-20);
        var start = end.AddDays(-Math.Max(days, 30));
        var approxBars = days * 8;
        return FetchHourlyBarsAsync(symbol, start, end, approxBars, cancellationToken);
    }

    private async Task<IReadOnlyList<BarData>> FetchHourlyBarsAsync(
        string symbol,
        DateTime start,
        DateTime end,
        int takeLast,
        CancellationToken cancellationToken)
    {
        var request = new HistoricalBarsRequest(symbol, start, end, BarTimeFrame.Hour)
        {
            Feed = MarketDataFeed.Iex,
            Pagination = { Size = 1000 }
        };

        var collected = new List<IBar>();
        do
        {
            var page = await _dataClient.GetHistoricalBarsAsync(request, cancellationToken);
            foreach (var bar in page.Items.SelectMany(kvp => kvp.Value))
            {
                collected.Add(bar);
            }

            request.Pagination.Token = page.NextPageToken;
        }
        while (!string.IsNullOrEmpty(request.Pagination.Token));

        return collected
            .GroupBy(b => b.TimeUtc)
            .Select(g => g.First())
            .OrderBy(b => b.TimeUtc)
            .TakeLast(Math.Max(takeLast, 50))
            .Select(b => new BarData(b.TimeUtc, b.Open, b.High, b.Low, b.Close, (long)b.Volume))
            .ToList();
    }

    public async Task<string> SubmitBracketBuyAsync(
        string symbol,
        decimal quantity,
        decimal stopPrice,
        decimal takeProfitPrice,
        CancellationToken cancellationToken)
    {
        var order = await _tradingClient.PostOrderAsync(
            new NewOrderRequest(symbol, OrderQuantity.FromInt64((long)quantity), OrderSide.Buy, OrderType.Market, TimeInForce.Day)
            {
                OrderClass = OrderClass.Bracket,
                TakeProfitLimitPrice = takeProfitPrice,
                StopLossStopPrice = stopPrice
            },
            cancellationToken);

        return order.OrderId.ToString();
    }

    public async Task<string> ClosePositionAsync(string symbol, CancellationToken cancellationToken)
    {
        var order = await _tradingClient.DeletePositionAsync(
            new DeletePositionRequest(symbol),
            cancellationToken);
        return order.OrderId.ToString();
    }

    public async Task<bool> IsMarketOpenAsync(CancellationToken cancellationToken)
    {
        var clock = await _tradingClient.GetClockAsync(cancellationToken);
        return clock.IsOpen;
    }

    public void Dispose()
    {
        _tradingClient.Dispose();
        _dataClient.Dispose();
    }
}
