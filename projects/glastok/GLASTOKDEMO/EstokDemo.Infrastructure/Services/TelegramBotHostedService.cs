using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Telegram.Bot;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Polling;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace EstokDemo.Infrastructure.Services;

public class TelegramBotHostedService : BackgroundService
{
    private readonly ILogger<TelegramBotHostedService> _logger;
    private readonly TelegramBotClient? _bot;
    private readonly bool _enablePolling;

    public TelegramBotHostedService(IConfiguration configuration, ILogger<TelegramBotHostedService> logger)
    {
        _logger = logger;
        _enablePolling = configuration.GetValue("Telegram:EnablePolling", true);
        var token = TelegramBotTokenHelper.Resolve(configuration);
        if (!string.IsNullOrWhiteSpace(token))
            _bot = new TelegramBotClient(token);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_bot == null)
        {
            _logger.LogWarning(
                "Telegram bot token yok, polling baslatilmiyor. " +
                "Token kaynaklari: appsettings / ortam -> Telegram:BotToken (veya Telegram__BotToken), " +
                "TELEGRAM_BOT_TOKEN; Development icin EstokDemo.API/appsettings.Development.json -> Telegram:BotToken.");
            return;
        }

        if (!_enablePolling)
        {
            _logger.LogInformation(
                "Telegram long polling kapali (Telegram:EnablePolling=false). " +
                "409 cakismasini onlemek veya ikinci API surecinde botu devre disi birakmak icin kullanilir.");
            return;
        }

        var receiverOptions = new ReceiverOptions
        {
            AllowedUpdates = new[] { UpdateType.Message }
        };

        _bot.StartReceiving(
            HandleUpdateAsync,
            HandleErrorAsync,
            receiverOptions,
            stoppingToken);

        _logger.LogInformation("Telegram bot polling baslatildi.");
        await Task.Delay(Timeout.Infinite, stoppingToken);
    }

    private async Task HandleUpdateAsync(ITelegramBotClient client, Update update, CancellationToken ct)
    {
        if (update.Message?.Text == null) return;

        var chatId = update.Message.Chat.Id;
        var text = update.Message.Text.Trim();

        if (text.Equals("/start", StringComparison.OrdinalIgnoreCase))
        {
            var response = $"Merhaba! Glastok bildirim botuna hosgeldiniz.\n\n" +
                           $"Chat ID'niz: {chatId}\n\n" +
                           $"Bu ID'yi Glastok uygulamasinda Telegram Bildirim Ayarlari sayfasina girerek bildirimleri aktif edebilirsiniz.";
            await client.SendMessage(chatId, response, cancellationToken: ct);
        }
        else if (text.Equals("/chatid", StringComparison.OrdinalIgnoreCase))
        {
            await client.SendMessage(chatId, $"Chat ID'niz: {chatId}", cancellationToken: ct);
        }
    }

    private Task HandleErrorAsync(ITelegramBotClient client, Exception exception, CancellationToken ct)
    {
        // Telegram: ayni botta yalnizca bir long-polling (getUpdates) akisi olabilir.
        if (exception is ApiRequestException { ErrorCode: 401 })
        {
            _logger.LogError(
                exception,
                "Telegram 401 Unauthorized: Bot token gecersiz veya iptal edilmis. " +
                "BotFather'dan yeni token alin; sunucu .env icinde TELEGRAM_BOT_TOKEN veya Telegram__BotToken " +
                "degerini guncelleyin (tirnak/bosluk olmadan). Eski token sizdirildiyse revoke edilmis olabilir.");
            return Task.CompletedTask;
        }

        if (exception is ApiRequestException { ErrorCode: 409 })
        {
            _logger.LogWarning(
                "Telegram 409 Conflict: Bu bot token'iyla baska bir getUpdates istegi aktif " +
                "(ikinci EstokDemo.API, baska makine, veya BotFather webhook + polling). " +
                "Cozum: fazla API surecini durdurun; gerekirse Telegram:EnablePolling=false; " +
                "webhook kullaniyorsaniz polling'i kapatın veya webhook'u silin.");
            return Task.CompletedTask;
        }

        _logger.LogError(exception, "Telegram bot polling hatasi.");
        return Task.CompletedTask;
    }
}
