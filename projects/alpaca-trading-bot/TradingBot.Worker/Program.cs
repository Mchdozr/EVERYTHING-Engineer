using Microsoft.Extensions.Options;
using TradingBot.Core.Abstractions;
using TradingBot.Core.Backtest;
using TradingBot.Core.Configuration;
using TradingBot.Core.Data;
using TradingBot.Core.Learning;
using TradingBot.Core.Risk;
using TradingBot.Core.Strategy;
using TradingBot.Worker.Services;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.Configure<BotOptions>(builder.Configuration.GetSection(BotOptions.SectionName));

var botOptions = builder.Configuration.GetSection(BotOptions.SectionName).Get<BotOptions>() ?? new BotOptions();
var dbPath = ResolveDatabasePath(builder.Environment.ContentRootPath, botOptions.DatabasePath);

builder.Services.AddSingleton<ITradeLogStore>(_ => new SqliteTradeLogStore(dbPath));
builder.Services.AddSingleton<ITradingStrategy>(sp =>
    StrategyFactory.Create(sp.GetRequiredService<IOptions<BotOptions>>()));
builder.Services.AddSingleton<IRiskManager, RiskManager>();
builder.Services.AddSingleton<BacktestEngine>();
builder.Services.AddSingleton<SelfImprovementEngine>();
builder.Services.AddSingleton<IBrokerClient, AlpacaBrokerClient>();
builder.Services.AddHostedService<TradingEngine>();

var host = builder.Build();
await host.RunAsync();

static string ResolveDatabasePath(string contentRoot, string configuredPath)
{
    if (Path.IsPathRooted(configuredPath))
    {
        return Path.GetFullPath(configuredPath);
    }

    var fromEnv = Environment.GetEnvironmentVariable("BOT_DATA_DIR");
    if (!string.IsNullOrWhiteSpace(fromEnv))
    {
        return Path.GetFullPath(Path.Combine(fromEnv, "trading.db"));
    }

    return Path.GetFullPath(Path.Combine(contentRoot, "..", configuredPath));
}
