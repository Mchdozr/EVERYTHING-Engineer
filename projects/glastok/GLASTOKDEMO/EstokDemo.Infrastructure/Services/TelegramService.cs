using System.Collections.Generic;
using System.Net;
using System.Net.Http.Json;
using EstokDemo.Application.Services;
using EstokDemo.Core.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace EstokDemo.Infrastructure.Services;

public class TelegramService : ITelegramService
{
    private readonly HttpClient _httpClient;
    private readonly string? _token;
    private readonly string _botUsername;
    private readonly IUserRepository _userRepository;
    private readonly ITelegramOutboxRepository _outbox;
    private readonly ILogger<TelegramService> _logger;
    private readonly SemaphoreSlim _readyLock = new(1, 1);
    private bool _isEnabled;
    private bool _validated;

    public bool IsTokenConfigured { get; }

    public bool IsBotReady => IsTokenConfigured && (!_validated || _isEnabled);

    public TelegramService(
        IConfiguration configuration,
        HttpClient httpClient,
        IUserRepository userRepository,
        ITelegramOutboxRepository outbox,
        ILogger<TelegramService> logger)
    {
        _userRepository = userRepository;
        _outbox = outbox;
        _logger = logger;
        _httpClient = httpClient;
        _httpClient.BaseAddress = new Uri("https://api.telegram.org/");

        _token = TelegramBotTokenHelper.Resolve(configuration);
        IsTokenConfigured = !string.IsNullOrWhiteSpace(_token);
        _botUsername = configuration["Telegram:BotUsername"]
            ?? Environment.GetEnvironmentVariable("TELEGRAM_BOT_USERNAME")
            ?? "GlastokBot";
        _isEnabled = IsTokenConfigured;
        if (!IsTokenConfigured)
        {
            _botUsername = string.Empty;
            _logger.LogWarning(
                "Telegram bot token bulunamadi. Telegram bildirimleri devre disi. " +
                "Kaynaklar: Telegram:BotToken / TELEGRAM_BOT_TOKEN; " +
                "Visual Studio: GLASTOKDEMO/.env veya API'yi yeniden baslatin.");
        }
    }

    public string GetBotUsername() => _botUsername;

    public async Task EnsureReadyAsync(CancellationToken cancellationToken = default)
    {
        if (!IsTokenConfigured || _validated)
            return;

        await _readyLock.WaitAsync(cancellationToken);
        try
        {
            if (_validated)
                return;
            _isEnabled = await ValidateTokenAsync(_token!, cancellationToken);
            _validated = true;
        }
        finally
        {
            _readyLock.Release();
        }
    }

    private async Task<bool> ValidateTokenAsync(string token, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await _httpClient.GetAsync(
                $"https://api.telegram.org/bot{token}/getMe",
                cancellationToken);
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                _logger.LogError(
                    "TELEGRAM_BOT_TOKEN gecersiz (401 Unauthorized). BotFather'dan yeni token alip .env dosyasini guncelleyin; eski token revoke edilmis olabilir.");
                return false;
            }

            response.EnsureSuccessStatusCode();
            _logger.LogInformation("Telegram token dogrulandi.");
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Telegram token dogrulanamadi; gonderim denemeleri yine de yapilabilir.");
            return true;
        }
    }

    public async Task<bool> SendMessageAsync(string chatId, string message, CancellationToken ct = default)
    {
        await EnsureReadyAsync(ct);
        if (!_isEnabled || string.IsNullOrWhiteSpace(_token))
        {
            _logger.LogWarning("Telegram gonderimi atlandi: bot devre disi veya token yok.");
            return false;
        }

        try
        {
            using var response = await _httpClient.PostAsJsonAsync(
                $"https://api.telegram.org/bot{_token}/sendMessage",
                new { chat_id = chatId, text = message },
                ct);

            if (response.IsSuccessStatusCode)
                return true;

            _logger.LogError(
                "Telegram mesaji reddedildi. ChatId: {ChatId}, HTTP: {StatusCode}",
                chatId,
                (int)response.StatusCode);
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Telegram mesaji gonderilemedi. ChatId: {ChatId}", chatId);
            return false;
        }
    }

    public Task SendNotificationToRoleAsync(string roleName, string message, CancellationToken ct = default)
        => SendNotificationToRolesAsync(new[] { roleName }, message, ct);

    public async Task SendNotificationToRolesAsync(IReadOnlyList<string> roleNames, string message, CancellationToken ct = default)
    {
        if (!IsTokenConfigured || roleNames.Count == 0)
            return;

        var chatIds = await _userRepository.GetTelegramChatIdsByRolesAsync(roleNames, ct);
        await EnqueueAsync(chatIds, message, ct);
    }

    public async Task SendNotificationToAllEnabledAsync(string message, CancellationToken ct = default)
    {
        if (!IsTokenConfigured)
            return;

        var chatIds = await _userRepository.GetTelegramChatIdsByRolesAsync(null, ct);
        await EnqueueAsync(chatIds, message, ct);
    }

    private async Task EnqueueAsync(IReadOnlyList<string> chatIds, string message, CancellationToken ct)
    {
        if (chatIds.Count == 0)
        {
            _logger.LogWarning("Telegram: bu mesaj icin hic alici yok.");
            return;
        }

        await _outbox.EnqueueAsync(chatIds.Select(id => (id, message)), ct);
    }
}
