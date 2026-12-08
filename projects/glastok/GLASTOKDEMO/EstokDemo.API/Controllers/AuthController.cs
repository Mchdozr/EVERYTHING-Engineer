using EstokDemo.API.Helpers;
using EstokDemo.API.Security;
using EstokDemo.Application.Services;
using EstokDemo.Core.Entities;
using EstokDemo.Core.Interfaces;
using EstokDemo.Shared.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using EstokDemo.API.Middleware;

namespace EstokDemo.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly IUserRepository _userRepository;
    private readonly IRefreshTokenRepository _refreshTokenRepository;
    private readonly IAuditLogService _auditLogService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AuthController> _logger;
    private readonly ILoginAttemptRepository _loginAttempts;
    private readonly IWebHostEnvironment _environment;

    public AuthController(
        IUserRepository userRepository,
        IRefreshTokenRepository refreshTokenRepository,
        IAuditLogService auditLogService,
        IUnitOfWork unitOfWork,
        IConfiguration configuration,
        ILogger<AuthController> logger,
        ILoginAttemptRepository loginAttempts,
        IWebHostEnvironment environment)
    {
        _userRepository = userRepository;
        _refreshTokenRepository = refreshTokenRepository;
        _auditLogService = auditLogService;
        _unitOfWork = unitOfWork;
        _configuration = configuration;
        _logger = logger;
        _loginAttempts = loginAttempts;
        _environment = environment;
    }

    /// <summary>
    /// Production'da cookie'ler her zaman Secure olmali. Reverse proxy arkasinda
    /// Request.IsHttps false donebilir; bu yuzden Development disinda zorla true.
    /// </summary>
    private bool ShouldUseSecureCookies() => !_environment.IsDevelopment() || Request.IsHttps;

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("LoginRateLimit")]
    public async Task<ActionResult<object>> Login([FromBody] Shared.DTOs.LoginRequest request)
    {
        try
        {
            var now = DateTime.UtcNow;
            // İki katmanlı kilit (Audit S1 — brute-force/lockout bypass):
            //  (1) {ip}:{username}  → 5 deneme / 15 dk (normal koruma)
            //  (2) {username}       → IP'den BAĞIMSIZ 20 deneme / 15 dk backstop
            // Saldırgan X-Client-IP'yi her denemede değiştirip (1)'i sıfırlasa bile,
            // (2) aynı kullanıcı adına yapılan toplam denemeyi sınırlar.
            var ipKey = GetLoginAttemptKey(request.Username);
            var userKey = GetUsernameLockKey(request.Username);
            var lockKeys = new[] { ipKey, userKey };
            // OPS-18: kilit veritabanında — yeniden başlatmada sıfırlanmaz, API kopyaları arasında paylaşılır.
            var lockedUntil = await _loginAttempts.GetLockedUntilAsync(lockKeys, now);
            if (lockedUntil.HasValue)
            {
                var waitSeconds = (int)Math.Ceiling((lockedUntil.Value - now).TotalSeconds);
                return StatusCode(StatusCodes.Status429TooManyRequests,
                    $"Çok fazla başarısız giriş denemesi. Lütfen {waitSeconds} saniye sonra tekrar deneyin.");
            }

            var user = await _userRepository.GetByUsernameAsync(request.Username);

            if (user == null || !user.IsActive || !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
            {
                // GUVENLIK: Anonim girdi — log'a yazmadan once truncate + hash, ham PII'i
                // (e-mail, telefon, isim) ILogger'a sizdirmiyoruz. Tam username AuditLog DB'sinde.
                _logger.LogWarning("Başarısız login denemesi: {UsernameHint}", HashUsernameForLog(request.Username));
                // Log failed login attempt
                await _auditLogService.LogLoginAsync(request.Username, success: false);
                await _loginAttempts.RegisterFailureAsync(ipKey, now, PerIpAttemptThreshold, AttemptWindow, LockoutDuration);
                await _loginAttempts.RegisterFailureAsync(userKey, now, PerUsernameAttemptThreshold, AttemptWindow, LockoutDuration);
                return Unauthorized("Kullanıcı adı veya şifre hatalı.");
            }

            await _loginAttempts.ResetAsync(lockKeys);

            // Update LastLoginAt
            user.LastLoginAt = DateTime.UtcNow;
            await _userRepository.UpdateAsync(user);
            await _unitOfWork.SaveChangesAsync();

            var token = GenerateJwtToken(user);
            var expirationMinutes = GetAccessTokenExpirationMinutes();

            // Set HttpOnly cookie for secure token storage
            var cookieOptions = new CookieOptions
            {
                HttpOnly = true,
                Secure = ShouldUseSecureCookies(),
                SameSite = SameSiteMode.Strict,
                Expires = DateTimeOffset.UtcNow.AddMinutes(expirationMinutes),
                Path = "/"
            };
            Response.Cookies.Append("glasstock-auth-token", token, cookieOptions);

            _logger.LogInformation("Başarılı login: {Username}", request.Username);
            await _auditLogService.LogLoginAsync(request.Username, success: true);

            // Create refresh token — entity DB'ye hash'lenmis halde, cookie'ye raw token gider.
            var ipAddress = GetClientIpAddress();
            var (refreshTokenEntity, rawRefreshToken) = EstokDemo.Core.Entities.RefreshToken.Create(user.Id, expirationDays: GetRefreshTokenExpirationDays(), ipAddress);
            await _refreshTokenRepository.AddAsync(refreshTokenEntity);

            // Set refresh token cookie
            var refreshCookieOptions = new CookieOptions
            {
                HttpOnly = true,
                Secure = ShouldUseSecureCookies(),
                SameSite = SameSiteMode.Strict,
                Expires = refreshTokenEntity.ExpiresAt,
                Path = "/api/auth"
            };
            Response.Cookies.Append("glasstock-refresh-token", rawRefreshToken, refreshCookieOptions);

            var permissions = user.GetPermissions();
            return Ok(new Shared.DTOs.LoginResponse
            {
                Token = token,
                // Blazor Server: HttpClient sunucudan API'ye gider; tarayici HttpOnly
                // cookie'si bu isteklere eklenmez. Silent refresh icin body'de donulur;
                // cookie ayrica set edilir (SPA / baska istemciler).
                RefreshToken = rawRefreshToken,
                User = new UserInfo
                {
                    Id = user.Id,
                    Username = user.Username,
                    Email = user.Email,
                    Role = user.Role.ToString(),
                    Permissions = MapPermissions(permissions)
                }
            });
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            // GUVENLIK: Username log'a hashlenmis halde gidiyor — ham PII bu kanaldan akmasin.
            _logger.LogError(ex, "Login işlemi sırasında hata oluştu: {UsernameHint}", HashUsernameForLog(request.Username));
            return StatusCode(500, "Giriş işlemi sırasında bir hata oluştu.");
        }
    }

    [HttpPost("logout")]
    [Authorize]
    [EnableRateLimiting("LogoutRateLimit")]
    public async Task<IActionResult> Logout([FromBody] RefreshTokenRequest? request = null)
    {
        // Clear the auth cookie
        Response.Cookies.Delete("glasstock-auth-token", new CookieOptions
        {
            HttpOnly = true,
            Secure = ShouldUseSecureCookies(),
            SameSite = SameSiteMode.Strict,
            Path = "/"
        });

        // Clear the refresh token cookie
        Response.Cookies.Delete("glasstock-refresh-token", new CookieOptions
        {
            HttpOnly = true,
            Secure = ShouldUseSecureCookies(),
            SameSite = SameSiteMode.Strict,
            Path = "/api/auth"
        });

        // GÜV-15: istemci kendi refresh token'ını gönderirse yalnızca bu cihazın oturumu kapanır;
        // token yoksa / bu kullanıcıya ait ve aktif değilse kullanıcının tüm refresh token'ları iptal edilir.
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (int.TryParse(userIdClaim, out var userId))
        {
            var ipAddress = GetClientIpAddress();
            var rawRefreshToken = request?.RefreshToken ?? Request.Cookies["glasstock-refresh-token"];
            var current = string.IsNullOrEmpty(rawRefreshToken)
                ? null
                : await _refreshTokenRepository.GetByTokenAsync(rawRefreshToken);
            if (current != null && current.UserId == userId && current.IsActive)
            {
                current.Revoke("Logged out", ipAddress);
                await _refreshTokenRepository.UpdateAsync(current);
            }
            else
            {
                await _refreshTokenRepository.RevokeAllByUserIdAsync(userId, "Logged out", ipAddress);
            }
        }

        var username = User.Identity?.Name;
        if (!string.IsNullOrWhiteSpace(username))
            await _auditLogService.LogLogoutAsync(username);

        _logger.LogInformation("User logged out: {Username}", User.Identity?.Name);
        return Ok(new { message = "Logged out successfully" });
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting("LoginRateLimit")]
    public async Task<ActionResult<object>> RefreshTokenAsync([FromBody] RefreshTokenRequest? request = null)
    {
        try
        {
            // Get refresh token from cookie or request body
            var refreshTokenValue = request?.RefreshToken
                ?? Request.Cookies["glasstock-refresh-token"];

            if (string.IsNullOrEmpty(refreshTokenValue))
            {
                return BadRequest("Refresh token is required");
            }

            var refreshToken = await _refreshTokenRepository.GetByTokenAsync(refreshTokenValue);

            if (refreshToken == null)
            {
                return Unauthorized("Invalid refresh token");
            }

            if (!refreshToken.IsActive)
            {
                // Token reuse detection - if a revoked token is used, revoke all tokens for user
                if (refreshToken.IsRevoked)
                {
                    var ipAddress = GetClientIpAddress();
                    await _refreshTokenRepository.RevokeAllByUserIdAsync(
                        refreshToken.UserId,
                        "Attempted reuse of revoked token",
                        ipAddress);
                    _logger.LogWarning("Refresh token reuse detected for user {UserId}", refreshToken.UserId);
                }
                return Unauthorized("Refresh token is no longer valid");
            }

            var user = refreshToken.User;
            if (user == null || !user.IsActive)
            {
                return Unauthorized("User not found or inactive");
            }

            // Generate new access token
            var accessToken = GenerateJwtToken(user);
            var expirationMinutes = GetAccessTokenExpirationMinutes();

            // Rotate refresh token (create new one and revoke old).
            // Atomicity-fix: rotasyonu tek transaction icinde yap — yoksa AddAsync ve
            // UpdateAsync iki ayri auto-commit acip ortada bir hata/crash iki gecerli
            // refresh token birakabiliyordu (token reuse detection bozulurdu).
            // RefreshTokenRepository transaction acikken SaveChanges'i UoW commit'ine birakir.
            var ipAddr = GetClientIpAddress();
            var (newRefreshTokenEntity, newRawRefreshToken) = EstokDemo.Core.Entities.RefreshToken.Create(user.Id, expirationDays: GetRefreshTokenExpirationDays(), ipAddr);
            await _unitOfWork.BeginTransactionAsync();
            try
            {
                await _refreshTokenRepository.AddAsync(newRefreshTokenEntity);
                refreshToken.Revoke("Replaced by new token", ipAddr, newRawRefreshToken);
                await _refreshTokenRepository.UpdateAsync(refreshToken);
                await _unitOfWork.SaveChangesAsync();
                await _unitOfWork.CommitTransactionAsync();
            }
            catch
            {
                await _unitOfWork.RollbackTransactionAsync();
                throw;
            }

            // Set new access token cookie
            var cookieOptions = new CookieOptions
            {
                HttpOnly = true,
                Secure = ShouldUseSecureCookies(),
                SameSite = SameSiteMode.Strict,
                Expires = DateTimeOffset.UtcNow.AddMinutes(expirationMinutes),
                Path = "/"
            };
            Response.Cookies.Append("glasstock-auth-token", accessToken, cookieOptions);

            // Set new refresh token cookie (raw token, sadece HttpOnly cookie'de)
            var refreshCookieOptions = new CookieOptions
            {
                HttpOnly = true,
                Secure = ShouldUseSecureCookies(),
                SameSite = SameSiteMode.Strict,
                Expires = newRefreshTokenEntity.ExpiresAt,
                Path = "/api/auth"
            };
            Response.Cookies.Append("glasstock-refresh-token", newRawRefreshToken, refreshCookieOptions);

            _logger.LogInformation("Token refreshed for user: {Username}", user.Username);

            var refreshPermissions = user.GetPermissions();
            return Ok(new Shared.DTOs.LoginResponse
            {
                Token = accessToken,
                RefreshToken = newRawRefreshToken,
                User = new UserInfo
                {
                    Id = user.Id,
                    Username = user.Username,
                    Email = user.Email,
                    Role = user.Role.ToString(),
                    Permissions = MapPermissions(refreshPermissions)
                }
            });
        }
        catch (Exception ex) when (!CentralExceptions.IsMapped(ex))
        {
            _logger.LogError(ex, "Token refresh failed");
            return StatusCode(500, "Token refresh failed");
        }
    }

    private string? GetClientIpAddress()
    {
        // Check for forwarded IP first (common in reverse proxy scenarios)
        var forwardedFor = Request.Headers["X-Forwarded-For"].FirstOrDefault();
        if (!string.IsNullOrEmpty(forwardedFor))
        {
            return forwardedFor.Split(',').First().Trim();
        }

        return HttpContext.Connection.RemoteIpAddress?.ToString();
    }

    // Lockout eşik/süreleri (Audit S1). Per-IP normal koruma; per-username backstop
    // IP spoofing ile bypass'a karşı toplam denemeyi kullanıcı adı başına sınırlar.
    private const int PerIpAttemptThreshold = 5;
    private const int PerUsernameAttemptThreshold = 20;
    private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);
    // Son başarısız denemeden bu süre geçince sayaç sıfırlanır (kilit süresi + 5 dk, önceki önbellek TTL'i).
    private static readonly TimeSpan AttemptWindow = TimeSpan.FromMinutes(20);

    private string GetLoginAttemptKey(string username)
    {
        // Blazor Server → API: TCP IP konteyner IP'sidir; X-Client-IP yalnızca
        // güvenilir iç ağdan gelen isteklerde kabul edilir (ClientIpResolver).
        var ip = ClientIpResolver.ResolveForLogin(HttpContext);
        return $"login-attempt:{ip}:{NormalizeUsernameForKey(username)}";
    }

    // IP'den BAĞIMSIZ, yalnızca kullanıcı adına göre kilit anahtarı (S1 backstop).
    private static string GetUsernameLockKey(string username)
        => $"login-attempt-user:{NormalizeUsernameForKey(username)}";

    // Anahtar DB'de 200 karakterle sınırlı; saldırganın gönderdiği uzun kullanıcı adı özetlenir.
    private static string NormalizeUsernameForKey(string? username)
    {
        var normalized = (username ?? string.Empty).Trim().ToLowerInvariant();
        if (normalized.Length <= 64)
            return normalized;
        return "sha256:" + Convert.ToHexString(
            System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(normalized)))[..32];
    }

    private int GetAccessTokenExpirationMinutes()
    {
        var jwtSettings = _configuration.GetSection("JwtSettings");
        // GÜV-02: kısa ömür (varsayılan 15 dk); oturum refresh token ile sürer, arayüz süre dolmadan yeniler.
        return int.TryParse(jwtSettings["ExpirationInMinutes"], out var expMinutes) && expMinutes > 0
            ? expMinutes
            : 15;
    }

    private int GetRefreshTokenExpirationDays()
    {
        var jwtSettings = _configuration.GetSection("JwtSettings");
        if (int.TryParse(jwtSettings["RefreshTokenExpirationDays"], out var days) && days is > 0 and <= 365)
            return days;
        return 7;
    }

    private string GenerateJwtToken(User user)
    {
        var jwtSettings = _configuration.GetSection("JwtSettings");

        // Production'da yalnizca env var; bkz. Program.cs.
        string? secretKey;
        if (_environment.IsDevelopment())
        {
            secretKey = Environment.GetEnvironmentVariable("JWT_SECRET_KEY")
                ?? _configuration["JwtSettings:SecretKey"];
        }
        else
        {
            secretKey = Environment.GetEnvironmentVariable("JWT_SECRET_KEY");
        }

        if (string.IsNullOrEmpty(secretKey))
            throw new InvalidOperationException("JWT SecretKey yapılandırılmadı.");

        var issuer = jwtSettings["Issuer"] ?? throw new InvalidOperationException("JWT Issuer not configured");
        var audience = jwtSettings["Audience"] ?? throw new InvalidOperationException("JWT Audience not configured");
        var expirationMinutes = GetAccessTokenExpirationMinutes();

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var permissions = user.GetPermissions();
        var permissionsJson = JsonSerializer.Serialize(MapPermissions(permissions));

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.Username),
            new Claim(ClaimTypes.Email, user.Email),
            new Claim(ClaimTypes.Role, user.Role.ToString()),
            new Claim("permissions", permissionsJson),
            new Claim(UserSessionValidator.SecurityStampClaim, user.SecurityStamp)
        };

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(expirationMinutes),
            signingCredentials: credentials
        );

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static UserPermissionsDto MapPermissions(UserPermissions p) => new()
    {
        CanViewDashboard = p.CanViewDashboard,
        CanUseQuickSale = p.CanUseQuickSale,
        CanViewProducts = p.CanViewProducts,
        CanEditProducts = p.CanEditProducts,
        CanDeleteProducts = p.CanDeleteProducts,
        CanViewCategories = p.CanViewCategories,
        CanEditCategories = p.CanEditCategories,
        CanDeleteCategories = p.CanDeleteCategories,
        CanViewWarehouses = p.CanViewWarehouses,
        CanEditWarehouses = p.CanEditWarehouses,
        CanDeleteWarehouses = p.CanDeleteWarehouses,
        CanViewStockMovements = p.CanViewStockMovements,
        CanCreateStockMovements = p.CanCreateStockMovements,
        CanViewReports = p.CanViewReports,
        CanViewAdvancedReports = p.CanViewAdvancedReports,
        CanImportData = p.CanImportData,
        CanManageSettings = p.CanManageSettings,
        CanViewSettingsProfile = p.CanViewSettingsProfile,
        CanAccessSettingsCompany = p.CanAccessSettingsCompany,
        CanAccessSettingsGeneral = p.CanAccessSettingsGeneral,
        CanAccessSettingsMenu = p.CanAccessSettingsMenu,
        CanAccessSettingsTelegram = p.CanAccessSettingsTelegram,
        CanManageCompanyProfile = p.CanManageCompanyProfile,
        CanViewEInvoice = p.CanViewEInvoice,
        CanSendEInvoice = p.CanSendEInvoice,
        CanCancelEInvoice = p.CanCancelEInvoice,
        CanViewCustomers = p.CanViewCustomers,
        CanEditCustomers = p.CanEditCustomers,
        CanDeleteCustomers = p.CanDeleteCustomers,
        CanViewSalesOrders = p.CanViewSalesOrders,
        CanCreateSalesOrders = p.CanCreateSalesOrders,
        CanConfirmSalesOrders = p.CanConfirmSalesOrders,
        CanViewSalesOrderPricing = p.CanViewSalesOrderPricing,
        CanManageSalesOrderFulfillment = p.CanManageSalesOrderFulfillment,
        CanCancelSalesOrders = p.CanCancelSalesOrders,
        CanViewInvoices = p.CanViewInvoices,
        CanCreateInvoices = p.CanCreateInvoices,
        CanIssueInvoices = p.CanIssueInvoices,
        CanCancelInvoices = p.CanCancelInvoices,
        CanExportReports = p.CanExportReports,
        CanManageUsers = p.CanManageUsers,
        CanViewActivityLogs = p.CanViewActivityLogs,
        CanViewNotifications = p.CanViewNotifications,
        CanUseGlobalSearch = p.CanUseGlobalSearch
    };

    // GUVENLIK: Anonim login girdisi log'a hash'lenmis ozet seklinde gider — boylece PII
    // (e-mail/telefon/isim) ham olarak ILogger'a akmaz, ama ayni saldirgan denemesi
    // korelasyon icin tutarli kalir. Tam username AuditLog DB'sinde tutuluyor.
    private static string HashUsernameForLog(string? username)
    {
        if (string.IsNullOrEmpty(username)) return "(empty)";
        Span<byte> hash = stackalloc byte[32];
        System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(username), hash);
        // 8 byte / 16 hex char — korelasyon icin yeterli, tersine cevirme zor.
        return Convert.ToHexString(hash[..8]);
    }
}

public class RefreshTokenRequest
{
    public string? RefreshToken { get; set; }
}

