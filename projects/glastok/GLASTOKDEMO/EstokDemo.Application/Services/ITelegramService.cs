namespace EstokDemo.Application.Services;

public interface ITelegramService
{
    /// <returns>true if the message was sent; false if bot disabled or Telegram API failed.</returns>
    Task<bool> SendMessageAsync(string chatId, string message, CancellationToken ct = default);
    Task SendNotificationToRoleAsync(string roleName, string message, CancellationToken ct = default);
    /// <summary>Aynı Telegram sohbetine (ChatId) tek mesaj; çoklu rol çağrılarını birleştirir.</summary>
    Task SendNotificationToRolesAsync(IReadOnlyList<string> roleNames, string message, CancellationToken ct = default);
    Task SendNotificationToAllEnabledAsync(string message, CancellationToken ct = default);
    Task EnsureReadyAsync(CancellationToken cancellationToken = default);
    string GetBotUsername();
    bool IsTokenConfigured { get; }
    bool IsBotReady { get; }
}
