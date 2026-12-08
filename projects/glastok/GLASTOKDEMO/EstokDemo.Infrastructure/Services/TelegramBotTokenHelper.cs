using Microsoft.Extensions.Configuration;

namespace EstokDemo.Infrastructure.Services;

/// <summary>
/// Docker'da bazen TELEGRAM_BOT_TOKEN doğrudan ortama yazılır; ASP.NET ise Telegram__BotToken bekler.
/// İkisini de kabul eder.
/// </summary>
internal static class TelegramBotTokenHelper
{
    internal static string? Resolve(IConfiguration configuration)
    {
        static string? Trimmed(string? s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            var t = s.Trim();
            if (t.Contains("YOUR_TELEGRAM", StringComparison.OrdinalIgnoreCase)
                || t.Contains("CHANGE_ME", StringComparison.OrdinalIgnoreCase))
                return null;
            return t;
        }

        // dotnet run + GLASTOKDEMO/.env: ortam değişkeni önce (User Secrets eski token ezmesin).
        foreach (var key in new[] { "TELEGRAM_BOT_TOKEN", "Telegram__BotToken" })
        {
            var envToken = Trimmed(Environment.GetEnvironmentVariable(key));
            if (envToken is not null)
                return envToken;
        }

        // appsettings / User Secrets yedek
        return Trimmed(configuration["Telegram:BotToken"]);
    }
}
