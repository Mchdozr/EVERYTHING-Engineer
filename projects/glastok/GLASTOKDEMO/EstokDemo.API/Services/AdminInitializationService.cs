using EstokDemo.API.Security;
using EstokDemo.Core.Entities;
using EstokDemo.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace EstokDemo.API.Services;

public interface IAdminInitializationService
{
    Task InitializeAdminUserAsync();
}

/// <summary>
/// Admin hesabını açılışta hazırlar.
/// <list type="bullet">
/// <item>Admin yoksa <c>ADMIN_PASSWORD</c> ile oluşturur.</item>
/// <item>Migration'ın eklediği seed admin (git geçmişindeki bilinen hash) ilk açılışta
/// <c>ADMIN_PASSWORD</c> ile değiştirilir; şifre verilmezse uygulama açılmaz (OPS-15).</item>
/// <item>Mevcut admin şifresine yalnızca tek seferlik <c>ADMIN_PASSWORD_RESET=true</c> ile dokunulur;
/// önceden her açılışta sıfırlanıyor, müşterinin değiştirdiği şifre kayboluyordu (OPS-14).</item>
/// </list>
/// </summary>
public class AdminInitializationService : IAdminInitializationService
{
    public const string AdminPasswordKey = "ADMIN_PASSWORD";
    public const string AdminPasswordResetKey = "ADMIN_PASSWORD_RESET";

    // InitialCreate ve AddBarcodeToProduct migration'larının Users(Id=1) için yazdığı hash'ler.
    private static readonly HashSet<string> SeededPasswordHashes = new(StringComparer.Ordinal)
    {
        "$2a$11$ipUTFpBf1IRJrswMFaKlReLK/lbkPbYxYbeh0vo9PG4fsfCSwO7bG",
        "$2a$11$NfgDFM2ILK8poEoomqleuOMByYqTWjyHKiLpojXe4Uvqqwt.BqSQG"
    };

    private readonly ApplicationDbContext _context;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AdminInitializationService> _logger;

    public AdminInitializationService(
        ApplicationDbContext context,
        IConfiguration configuration,
        ILogger<AdminInitializationService> logger)
    {
        _context = context;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task InitializeAdminUserAsync()
    {
        try
        {
            var adminPassword = _configuration[AdminPasswordKey];
            var admin = await _context.Users.FirstOrDefaultAsync(u => u.Username == "admin");

            if (admin != null && SeededPasswordHashes.Contains(admin.PasswordHash))
            {
                admin.PasswordHash = BCrypt.Net.BCrypt.HashPassword(RequireValidPassword(adminPassword,
                    "Admin hesabı migration'daki bilinen (repoda duran) şifreyle duruyor."));
                await _context.SaveChangesAsync();
                _logger.LogWarning("Seed admin şifresi ADMIN_PASSWORD ile değiştirildi (ilk kurulum).");
                return;
            }

            if (admin != null || await _context.Users.AnyAsync(u => u.Role == UserRole.Admin))
            {
                if (admin != null && IsResetRequested())
                {
                    var password = RequireValidPassword(adminPassword, "ADMIN_PASSWORD_RESET=true verildi.");
                    if (!BCrypt.Net.BCrypt.Verify(password, admin.PasswordHash))
                    {
                        admin.PasswordHash = BCrypt.Net.BCrypt.HashPassword(password);
                        await _context.SaveChangesAsync();
                    }

                    _logger.LogWarning(
                        "ADMIN_PASSWORD_RESET=true: admin şifresi ADMIN_PASSWORD'a sıfırlandı. " +
                        "Bayrağı .env'den kaldırın; aksi halde her açılışta yeniden sıfırlanır.");
                }
                else
                {
                    _logger.LogInformation(
                        "Admin hesabı mevcut; şifreye dokunulmadı (sıfırlamak için ADMIN_PASSWORD_RESET=true).");
                }

                return;
            }

            var adminUser = new User
            {
                Username = "admin",
                Email = "admin@estokdemo.com",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(RequireValidPassword(adminPassword,
                    "Veritabanında admin hesabı yok.")),
                Role = UserRole.Admin,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            };

            _context.Users.Add(adminUser);
            await _context.SaveChangesAsync();

            _logger.LogInformation(
                "Admin user created successfully. Username: admin, Email: admin@estokdemo.com");
        }
        catch (Exception ex)
        {
            // Migration / schema-update yoluyla tutarlı: startup'ta fail-fast politikası.
            // Orchestrator yeniden başlatsın, host yarım şema/admin ile açılmasın.
            _logger.LogCritical(ex, "Failed to initialize admin user. Host başlatılmıyor.");
            throw;
        }
    }

    private bool IsResetRequested()
        => string.Equals(_configuration[AdminPasswordResetKey], "true", StringComparison.OrdinalIgnoreCase);

    private static string RequireValidPassword(string? password, string reason)
    {
        if (string.IsNullOrEmpty(password))
            throw new InvalidOperationException($"{reason} ADMIN_PASSWORD ortam değişkenini verin.");

        if (!PasswordPolicy.IsComplex(password))
            throw new InvalidOperationException($"{reason} ADMIN_PASSWORD {PasswordPolicy.ComplexityMessage}");

        return password;
    }
}
