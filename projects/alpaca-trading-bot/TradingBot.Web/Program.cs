using TradingBot.Core.Configuration;
using TradingBot.Core.Data;
using TradingBot.Web.Components;
using TradingBot.Web.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<BotOptions>(builder.Configuration.GetSection(BotOptions.SectionName));

var botOptions = builder.Configuration.GetSection(BotOptions.SectionName).Get<BotOptions>() ?? new BotOptions();
var dbPath = ResolveDatabasePath(builder.Environment.ContentRootPath, botOptions.DatabasePath);

builder.Services.AddSingleton<ITradeLogStore>(_ => new SqliteTradeLogStore(dbPath));
builder.Services.AddSingleton<DashboardService>();
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var store = scope.ServiceProvider.GetRequiredService<ITradeLogStore>();
    await store.InitializeAsync();
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}

// Cloud/container: HTTP only (TLS at reverse proxy)
if (!string.Equals(Environment.GetEnvironmentVariable("DISABLE_HTTPS_REDIRECT"), "1", StringComparison.Ordinal)
    && app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}
app.UseStaticFiles();
app.UseAntiforgery();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();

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
