using EstokDemo.Application.Services;
using EstokDemo.Core.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EstokDemo.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class TelegramController : ControllerBase
{
    private readonly IUserRepository _userRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ITelegramService _telegramService;

    public TelegramController(
        IUserRepository userRepository,
        IUnitOfWork unitOfWork,
        ITelegramService telegramService)
    {
        _userRepository = userRepository;
        _unitOfWork = unitOfWork;
        _telegramService = telegramService;
    }

    [HttpGet("settings")]
    public async Task<IActionResult> GetSettings()
    {
        var userId = GetUserId();
        var user = await _userRepository.GetByIdAsync(userId);
        if (user == null) return NotFound();

        return Ok(new TelegramSettingsDto
        {
            TelegramChatId = user.TelegramChatId,
            IsEnabled = user.TelegramNotificationsEnabled,
            BotUsername = _telegramService.GetBotUsername(),
            BotConfigured = _telegramService.IsTokenConfigured,
            BotReady = _telegramService.IsBotReady
        });
    }

    [HttpPost("settings")]
    public async Task<IActionResult> UpdateSettings([FromBody] UpdateTelegramSettingsRequest request)
    {
        var userId = GetUserId();
        var user = await _userRepository.GetByIdAsync(userId);
        if (user == null) return NotFound();

        user.TelegramChatId = request.TelegramChatId?.Trim();
        user.TelegramNotificationsEnabled = request.IsEnabled && !string.IsNullOrWhiteSpace(request.TelegramChatId);

        await _userRepository.UpdateAsync(user);
        await _unitOfWork.SaveChangesAsync();

        return Ok(new { message = "Telegram ayarları güncellendi." });
    }

    [HttpPost("test")]
    public async Task<IActionResult> SendTestMessage()
    {
        var userId = GetUserId();
        var user = await _userRepository.GetByIdAsync(userId);
        if (user == null) return NotFound();

        // Güvenlik (Audit S3): Test mesajı YALNIZCA kullanıcının kayıtlı chat ID'sine
        // gönderilir. Önceden body'den gelen rastgele bir TelegramChatId doğrudan
        // kullanılıyordu; bu, kimliği doğrulanmış bir kullanıcının sunucunun bot'uyla
        // istediği chat'e mesaj attırabilmesine (kötüye kullanım) yol açıyordu.
        // Yeni bir ID denenecekse istemci önce /settings ile kaydeder, sonra test eder.
        var chatId = user.TelegramChatId?.Trim();

        if (string.IsNullOrWhiteSpace(chatId))
            return BadRequest(new { error = "Telegram Chat ID tanımlanmamış. Önce Chat ID'yi kaydedin." });

        if (!_telegramService.IsTokenConfigured)
            return BadRequest(new
            {
                error = "Telegram bot token bulunamadı. GLASTOKDEMO/.env içinde TELEGRAM_BOT_TOKEN tanımlayın ve API'yi yeniden başlatın (Visual Studio'da .env otomatik okunmuyordu — düzeltildi)."
            });

        if (!_telegramService.IsBotReady)
            return BadRequest(new
            {
                error = "Telegram bot token geçersiz veya süresi dolmuş. BotFather'dan yeni token alın, .env dosyasını güncelleyin ve API'yi yeniden başlatın."
            });

        var sent = await _telegramService.SendMessageAsync(chatId, "✅ Glastok test bildirimi başarılı!");
        if (!sent)
            return BadRequest(new
            {
                error = "Telegram mesajı gönderilemedi. Bot token, Chat ID ve botta /start komutunu kontrol edin."
            });

        return Ok(new { message = "Test mesajı gönderildi." });
    }

    private int GetUserId()
    {
        var claim = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier);
        return int.Parse(claim?.Value ?? "0");
    }
}

public class TelegramSettingsDto
{
    public string? TelegramChatId { get; set; }
    public bool IsEnabled { get; set; }
    public string BotUsername { get; set; } = string.Empty;
    public bool BotConfigured { get; set; }
    public bool BotReady { get; set; }
}

public class UpdateTelegramSettingsRequest
{
    public string? TelegramChatId { get; set; }
    public bool IsEnabled { get; set; }
}
