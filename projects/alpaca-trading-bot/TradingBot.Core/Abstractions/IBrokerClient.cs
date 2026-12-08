using TradingBot.Core.Models;

namespace TradingBot.Core.Abstractions;

public interface IBrokerClient
{
    Task<AccountSnapshot> GetAccountAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<PositionInfo>> GetPositionsAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<BarData>> GetHourlyBarsAsync(string symbol, int lookback, CancellationToken cancellationToken);
    Task<IReadOnlyList<BarData>> GetHourlyBarsForDaysAsync(string symbol, int days, CancellationToken cancellationToken);
    Task<string> SubmitBracketBuyAsync(string symbol, decimal quantity, decimal stopPrice, decimal takeProfitPrice, CancellationToken cancellationToken);
    Task<string> ClosePositionAsync(string symbol, CancellationToken cancellationToken);
    Task<bool> IsMarketOpenAsync(CancellationToken cancellationToken);
}
