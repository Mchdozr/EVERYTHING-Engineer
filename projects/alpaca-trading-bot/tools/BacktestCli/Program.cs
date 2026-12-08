using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TradingBot.Core.Abstractions;
using TradingBot.Core.Backtest;
using TradingBot.Core.Configuration;
using TradingBot.Core.Models;
using TradingBot.Core.Risk;
using TradingBot.Core.Strategy;
using TradingBot.Worker.Services;

var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
var workerDir = Path.Combine(root, "TradingBot.Worker");
var secretsPath = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
    "Microsoft", "UserSecrets",
    "dotnet-TradingBot.Worker-2a3c88e5-9658-456f-9727-da9a1cd61d7e",
    "secrets.json");
Console.WriteLine($"root={root}");
var config = new ConfigurationBuilder()
    .SetBasePath(workerDir)
    .AddJsonFile("appsettings.json", optional: false)
    .AddJsonFile(secretsPath, optional: true)
    .AddEnvironmentVariables()
    .Build();

var services = new ServiceCollection();
services.AddLogging(b => b.AddConsole().SetMinimumLevel(LogLevel.Warning));
services.Configure<BotOptions>(config.GetSection(BotOptions.SectionName));
services.AddSingleton<ITradingStrategy>(sp => StrategyFactory.Create(sp.GetRequiredService<IOptions<BotOptions>>()));
services.AddSingleton<IRiskManager, RiskManager>();
services.AddSingleton<BacktestEngine>();
services.AddSingleton<IBrokerClient, AlpacaBrokerClient>();

await using var sp = services.BuildServiceProvider();
var options = sp.GetRequiredService<IOptions<BotOptions>>().Value;
var broker = sp.GetRequiredService<IBrokerClient>();
var strategy = sp.GetRequiredService<ITradingStrategy>();
var risk = sp.GetRequiredService<IRiskManager>();
var engine = sp.GetRequiredService<BacktestEngine>();

Console.WriteLine($"Strategy={options.StrategyName} Days={options.BacktestDays}");
var map = new Dictionary<string, IReadOnlyList<BarData>>(StringComparer.OrdinalIgnoreCase);
foreach (var symbol in options.DistinctWatchlist)
{
    try
    {
        var bars = await broker.GetHourlyBarsForDaysAsync(symbol, options.BacktestDays, CancellationToken.None);
        map[symbol] = bars;
        Console.WriteLine($"  {symbol}: {bars.Count} bars");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"  {symbol}: FAIL {ex.Message}");
    }
}

var result = engine.Run(options.StrategyName, strategy, risk, map);
Console.WriteLine("---RESULT---");
Console.WriteLine($"Return={result.TotalReturnPercent:P4}");
Console.WriteLine($"MaxDD={result.MaxDrawdownPercent:P4}");
Console.WriteLine($"Trades={result.TradeCount}");
Console.WriteLine($"WinRate={result.WinRate:P2}");
Console.WriteLine($"ProfitFactor={result.ProfitFactor:F2}");
Console.WriteLine(result.Message);
