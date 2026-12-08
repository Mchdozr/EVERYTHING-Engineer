using EstokDemo.API.Security;
using EstokDemo.Shared;
using EstokDemo.Application.Services;
using EstokDemo.Core.Entities;
using EstokDemo.Core.Interfaces;
using EstokDemo.Shared.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.Security.Claims;
using System.Text.Json;

namespace EstokDemo.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = Roles.Admin)]
[EnableRateLimiting("AdminApiRateLimit")]
public class UsersController : ControllerBase
{
    private readonly IUserRepository _userRepository;
    private readonly IAuditLogRepository _auditLogRepository;
    private readonly IAuditLogService _auditLogService;
    private readonly IRefreshTokenRepository _refreshTokenRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly UserSessionValidator _sessionValidator;
    private readonly ILogger<UsersController> _logger;

    public UsersController(
        IUserRepository userRepository,
        IAuditLogRepository auditLogRepository,
        IAuditLogService auditLogService,
        IRefreshTokenRepository refreshTokenRepository,
        IUnitOfWork unitOfWork,
        UserSessionValidator sessionValidator,
        ILogger<UsersController> logger)
    {
        _userRepository = userRepository;
        _auditLogRepository = auditLogRepository;
        _auditLogService = auditLogService;
        _refreshTokenRepository = refreshTokenRepository;
        _unitOfWork = unitOfWork;
        _sessionValidator = sessionValidator;
        _logger = logger;
    }

    private const int MaxUsersPageSize = 100;
    private const int DefaultUsersPageSize = 50;

    [HttpGet]
    public async Task<ActionResult<List<UserListDto>>> GetAll(
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = DefaultUsersPageSize)
    {
        // Tum tablo dump'i yapilamasin diye sayfalanmis donus.
        if (pageNumber < 1) pageNumber = 1;
        if (pageSize < 1 || pageSize > MaxUsersPageSize) pageSize = DefaultUsersPageSize;

        var users = await _userRepository.GetAllAsync();
        var allUsers = users.ToList();
        var totalCount = allUsers.Count;

        var paged = allUsers
            .OrderBy(u => u.Id)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(u => new UserListDto
            {
                Id = u.Id,
                Username = u.Username,
                Email = u.Email,
                Role = u.Role.ToString(),
                IsActive = u.IsActive,
                CreatedAt = u.CreatedAt,
                LastLoginAt = u.LastLoginAt,
                CreatedByUsername = u.CreatedById.HasValue
                    ? allUsers.FirstOrDefault(x => x.Id == u.CreatedById)?.Username
                    : null,
                Phone = u.Phone
            }).ToList();

        Response.Headers["X-Total-Count"] = totalCount.ToString();
        return Ok(paged);
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<UserDetailDto>> GetById(int id)
    {
        var user = await _userRepository.GetByIdAsync(id);
        if (user == null)
            return NotFound("Kullanıcı bulunamadı.");

        string? createdByUsername = null;
        if (user.CreatedById.HasValue)
        {
            var creator = await _userRepository.GetByIdAsync(user.CreatedById.Value);
            createdByUsername = creator?.Username;
        }

        var permissions = user.GetPermissions();
        var dto = new UserDetailDto
        {
            Id = user.Id,
            Username = user.Username,
            Email = user.Email,
            Role = user.Role.ToString(),
            IsActive = user.IsActive,
            CreatedAt = user.CreatedAt,
            UpdatedAt = user.UpdatedAt,
            LastLoginAt = user.LastLoginAt,
            CreatedByUsername = createdByUsername,
            Phone = user.Phone,
            Permissions = MapPermissions(permissions)
        };

        return Ok(dto);
    }

    [HttpPost]
    public async Task<ActionResult<UserDetailDto>> Create([FromBody] CreateUserRequest request)
    {
        if (!PasswordPolicy.IsComplex(request.Password))
            return BadRequest(PasswordPolicy.ComplexityMessage);

        // Strict role parse: geçersiz rol sessizce User'a düşmemeli (öngörülemeyen
        // izin matrisi yaratabilir). Rol enum değerinden biri olmalı.
        if (!Enum.TryParse<UserRole>(request.Role, ignoreCase: true, out var role)
            || !Enum.IsDefined(typeof(UserRole), role))
        {
            return BadRequest($"Geçersiz rol: '{request.Role}'. Geçerli değerler: {string.Join(", ", Enum.GetNames<UserRole>())}");
        }

        var existing = await _userRepository.GetByUsernameAsync(request.Username);
        if (existing != null)
            return Conflict("Bu kullanıcı adı zaten mevcut.");

        var emailCheck = await _userRepository.GetByEmailAsync(request.Email);
        if (emailCheck != null)
            return Conflict("Bu email adresi zaten kullanılıyor.");

        var currentUserId = GetCurrentUserId();

        var user = new User
        {
            Username = request.Username,
            Email = request.Email,
            Phone = request.Phone,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password),
            Role = role,
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            CreatedById = currentUserId
        };

        if (UserPermissionsTemplates.HasAnyGrant(request.Permissions))
        {
            var perms = MapFromDto(request.Permissions);
            user.SetPermissions(perms);
        }

        await _userRepository.AddAsync(user);
        await _unitOfWork.SaveChangesAsync();

        await _auditLogService.LogCreateAsync("User", user.Id, user.Username);

        _logger.LogInformation("Yeni kullanıcı oluşturuldu: {Username} (ID: {Id})", user.Username, user.Id);

        return CreatedAtAction(nameof(GetById), new { id = user.Id }, new UserDetailDto
        {
            Id = user.Id,
            Username = user.Username,
            Email = user.Email,
            Role = user.Role.ToString(),
            IsActive = user.IsActive,
            CreatedAt = user.CreatedAt,
            Phone = user.Phone,
            Permissions = request.Permissions
        });
    }

    [HttpPut("{id}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateUserRequest request)
    {
        var user = await _userRepository.GetByIdAsync(id);
        if (user == null)
            return NotFound("Kullanıcı bulunamadı.");

        if (string.IsNullOrWhiteSpace(request.Username))
            return BadRequest("Kullanıcı adı zorunludur.");

        var normalizedUsername = request.Username.Trim();
        var existingByUsername = await _userRepository.GetByUsernameAsync(normalizedUsername);
        if (existingByUsername != null && existingByUsername.Id != id)
            return Conflict("Bu kullanıcı adı zaten mevcut.");

        var currentUserId = GetCurrentUserId();
        var isSelf = currentUserId.HasValue && currentUserId.Value == user.Id;

        if (user.Role == UserRole.Admin && isSelf)
        {
            // Self-protection: Admin kendi rolunu, IsActive bayragini veya
            // izinlerini sifirlayamaz — aksi halde sistem yonetiminden tek
            // hareketle kilitlenebilir (self-lockout / sabotaj vektoru).
            if (request.Role != "Admin")
                return BadRequest("Kendi admin rolünüzü değiştiremezsiniz.");
            if (!request.IsActive)
                return BadRequest("Kendi hesabınızı pasifize edemezsiniz.");
        }

        // Strict role parse — geçersiz rol BadRequest döner (sessizce User'a düşmez).
        if (!Enum.TryParse<UserRole>(request.Role, ignoreCase: true, out var role)
            || !Enum.IsDefined(typeof(UserRole), role))
        {
            return BadRequest($"Geçersiz rol: '{request.Role}'. Geçerli değerler: {string.Join(", ", Enum.GetNames<UserRole>())}");
        }

        // Peer-admin protection (ChangePassword guard'ina simetrik): bir admin
        // baska bir admin'i demote / deaktive edemesin. Yalnizca kullanici
        // kendi kaydini guncelliyorsa (yukaridaki guard ile) gecirilir.
        if (user.Role == UserRole.Admin && !isSelf
            && (role != UserRole.Admin || !request.IsActive))
        {
            return Forbid();
        }

        // Last-admin guard: bir admin'i demote/deaktive ederken, aktif baska
        // admin kalmiyorsa reddet — kalici admin kayipina karsi koruma.
        var demotingAdmin = user.Role == UserRole.Admin
            && (role != UserRole.Admin || !request.IsActive);
        if (demotingAdmin)
        {
            var allUsers = await _userRepository.GetAllAsync();
            var otherActiveAdmins = allUsers.Count(u =>
                u.Id != user.Id && u.Role == UserRole.Admin && u.IsActive);
            if (otherActiveAdmins == 0)
                return BadRequest("Sistemdeki son aktif admin demote/deaktive edilemez.");
        }

        var oldUsername = user.Username;
        var oldRole = user.Role;
        var oldIsActive = user.IsActive;
        var oldPermissionsJson = user.PermissionsJson;
        user.Username = normalizedUsername;
        user.Email = request.Email;
        user.Phone = request.Phone;
        user.Role = role;
        user.IsActive = request.IsActive;
        user.UpdatedAt = DateTime.UtcNow;

        var perms = MapFromDto(request.Permissions);
        user.SetPermissions(perms);

        // Role / IsActive / Permissions JWT'ye gömülü: değiştiyse oturumlar sonlandırılır. GÜV-02/03:
        // güvenlik damgası elindeki access token'ı da anında geçersiz kılar (refresh iptali yetmiyordu).
        // Yalnızca ad / e-posta / telefon değiştiyse oturum korunur.
        var sessionsInvalidated = oldRole != user.Role
            || oldIsActive != user.IsActive
            || !string.Equals(oldPermissionsJson, user.PermissionsJson, StringComparison.Ordinal);
        if (sessionsInvalidated)
            user.RotateSecurityStamp();

        await _userRepository.UpdateAsync(user);

        if (sessionsInvalidated)
        {
            await _refreshTokenRepository.RevokeAllByUserIdAsync(
                user.Id,
                reason: "User updated (role/permissions/active state)",
                ipAddress: HttpContext.Connection.RemoteIpAddress?.ToString());
        }

        await _unitOfWork.SaveChangesAsync();
        _sessionValidator.Invalidate(user.Id);

        await _auditLogService.LogUpdateAsync("User", user.Id, user.Username,
            $"Username: {oldUsername} -> {user.Username}, Role: {oldRole} -> {user.Role}, IsActive: {oldIsActive} -> {user.IsActive}"
            + (sessionsInvalidated ? " (oturumlar sonlandırıldı)" : string.Empty));

        return Ok();
    }

    // Bare [Authorize] sinif-seviyesi [Authorize(Roles=Admin)]'i bu action icin
    // "herhangi bir kimligi dogrulanmis kullanici"ya gevsetir; boylece normal kullanici
    // kendi sifresini degistirebilir. Asagidaki (!isSelf && !Admin) guard'i yetkiyi daraltir:
    // self-disi cagrilar yine yalnizca Admin tarafindan yapilabilir.
    [Authorize]
    [HttpPut("{id}/password")]
    [EnableRateLimiting("PasswordChangeRateLimit")]
    public async Task<IActionResult> ChangePassword(int id, [FromBody] ChangePasswordRequest request)
    {
        if (!PasswordPolicy.IsComplex(request.NewPassword))
            return BadRequest(PasswordPolicy.ComplexityMessage);

        var user = await _userRepository.GetByIdAsync(id);
        if (user == null)
            return NotFound("Kullanıcı bulunamadı.");

        // Yetki guard'lari:
        //   - Kullanici kendi sifresini degistiriyorsa CurrentPassword zorunlu.
        //   - Admin baska bir Admin'in sifresini degistiremez (yatay yetki yukseltme onleme).
        var currentUserIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(currentUserIdClaim, out var currentUserId))
            return Unauthorized();

        var isSelf = currentUserId == id;
        // Self-disi (baskasinin sifresini degistirme) yalnizca Admin'e acik.
        if (!isSelf && !User.IsInRole(Roles.Admin))
            return Forbid();

        if (isSelf)
        {
            if (string.IsNullOrEmpty(request.CurrentPassword))
                return BadRequest("Mevcut şifre zorunludur.");

            if (!BCrypt.Net.BCrypt.Verify(request.CurrentPassword, user.PasswordHash))
                return BadRequest("Mevcut şifre hatalı.");
        }
        else if (user.Role == UserRole.Admin)
        {
            // Bir admin'in baska bir admin'in sifresini degistirmesini engelle.
            return Forbid();
        }

        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.NewPassword);
        user.UpdatedAt = DateTime.UtcNow;
        user.RotateSecurityStamp();

        await _userRepository.UpdateAsync(user);

        // Sifre degisikligi sonrasi tum refresh token'lari iptal et — admin reset
        // saldiriyi durdurmak icin kullaniliyorsa eski oturumlar derhal sonlanmali.
        await _refreshTokenRepository.RevokeAllByUserIdAsync(
            user.Id,
            reason: isSelf ? "Password changed" : "Password reset by admin",
            ipAddress: HttpContext.Connection.RemoteIpAddress?.ToString());

        await _unitOfWork.SaveChangesAsync();
        _sessionValidator.Invalidate(user.Id);

        await _auditLogService.LogUpdateAsync("User", user.Id, user.Username,
            isSelf
                ? "Şifre değiştirildi (kendi) - refresh tokenlar iptal edildi"
                : "Şifre admin tarafından sıfırlandı - refresh tokenlar iptal edildi");

        _logger.LogInformation("Kullanıcı şifresi değiştirildi: {Username} (ID: {Id}, Self: {Self})",
            user.Username, user.Id, isSelf);

        return Ok();
    }

    [HttpPut("{id}/permissions")]
    public async Task<IActionResult> UpdatePermissions(int id, [FromBody] UserPermissionsDto permissionsDto)
    {
        var user = await _userRepository.GetByIdAsync(id);
        if (user == null)
            return NotFound("Kullanıcı bulunamadı.");

        var perms = MapFromDto(permissionsDto);
        user.SetPermissions(perms);
        user.UpdatedAt = DateTime.UtcNow;
        user.RotateSecurityStamp();

        // Atomicity-fix: user-permission edit + refresh token revoke + audit log uc ayri
        // commit'tey di — arada bir hata permissions degismis ama tokenlar canli ya da
        // tokenlar revoked ama audit kaydi yok birakiyordu. Tek transaction icinde topla.
        // RefreshTokenRepository ve AuditLogRepository transaction acikken kendi
        // SaveChanges'lerini UoW commit'ine birakir.
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            await _userRepository.UpdateAsync(user);

            // Permissions JWT claim'inde gomulu — eski token gecerli kalmasin diye
            // refresh token'lari iptal et, kullanici tekrar login olsun.
            await _refreshTokenRepository.RevokeAllByUserIdAsync(
                user.Id,
                reason: "Permissions updated",
                ipAddress: HttpContext.Connection.RemoteIpAddress?.ToString());

            await _auditLogService.LogUpdateAsync("User", user.Id, user.Username, "İzinler güncellendi (refresh tokenlar iptal edildi)");

            await _unitOfWork.SaveChangesAsync();
            await _unitOfWork.CommitTransactionAsync();
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw;
        }

        _sessionValidator.Invalidate(user.Id);
        return Ok();
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> Delete(int id)
    {
        var user = await _userRepository.GetByIdAsync(id);
        if (user == null)
            return NotFound("Kullanıcı bulunamadı.");

        if (user.Id == GetCurrentUserId())
            return BadRequest("Kendi hesabınızı silemezsiniz.");

        // Peer-admin protection: bir admin baska bir admin'i deaktive edemez
        // (ChangePassword/Update guard'larina simetrik). Aksi halde rogue admin
        // tum digerlerini kilitleyip platform yonetimini ele gecirebilir.
        if (user.Role == UserRole.Admin)
        {
            return Forbid();
        }

        user.IsActive = false;
        user.UpdatedAt = DateTime.UtcNow;
        user.RotateSecurityStamp();

        await _userRepository.UpdateAsync(user);

        // Deaktivasyon sonrasi tum oturumlari iptal et — JWT access token'i
        // (default 60dk) IsActive=false oldugunda online dogrulanmadigi icin
        // refresh akisini engelleyerek erisimi an/anlik sonlandiriyoruz.
        await _refreshTokenRepository.RevokeAllByUserIdAsync(
            user.Id,
            reason: "User deactivated by admin",
            ipAddress: HttpContext.Connection.RemoteIpAddress?.ToString());

        await _unitOfWork.SaveChangesAsync();
        _sessionValidator.Invalidate(user.Id);

        await _auditLogService.LogDeleteAsync("User", user.Id, user.Username,
            "Admin tarafından deaktive edildi (refresh tokenlar iptal edildi)");

        return Ok();
    }

    [HttpGet("activity-log")]
    public async Task<ActionResult<PagedActivityLogResponse>> GetActivityLog(
        [FromQuery] string? username,
        [FromQuery] string? actionType,
        [FromQuery] string? entityType,
        [FromQuery] DateTime? fromDate,
        [FromQuery] DateTime? toDate,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 50)
    {
        // Defense-in-depth: class-level [Authorize(Roles=Admin)] zaten gerek sart;
        // bu kontrol Admin short-circuit'i (PermissionExtensions.HasPermission)
        // kaldirildiginda etkin olacak. Su an Admin icin daima true donuyor —
        // CanViewActivityLogs UI bayragi bilincli olarak admin'e dayatilmiyor.
        if (!User.HasPermission(p => p.CanViewActivityLogs))
            return Forbid();

        // Pagination ve tarih aralığı koruması — admin endpoint olsa da audit log
        // milyonlarca kayıt içerebileceğinden cap zorunlu.
        if (pageNumber < 1) pageNumber = 1;
        if (pageSize < 1 || pageSize > 200) pageSize = 50;

        var dateError = EstokDemo.API.Common.DateRangeGuard.Validate(fromDate, toDate);
        if (dateError != null) return BadRequest(dateError);

        AuditActionType? actionTypeEnum = null;
        if (!string.IsNullOrEmpty(actionType) && Enum.TryParse<AuditActionType>(actionType, true, out var parsed))
            actionTypeEnum = parsed;

        var (items, totalCount) = await _auditLogRepository.GetPagedAsync(
            pageNumber, pageSize, actionTypeEnum, entityType, username, fromDate, toDate);

        var result = new PagedActivityLogResponse
        {
            TotalCount = totalCount,
            PageNumber = pageNumber,
            PageSize = pageSize,
            Items = items.Select(a => new ActivityLogDto
            {
                Id = a.Id,
                ActionType = a.ActionType.ToString(),
                EntityType = a.EntityType,
                EntityId = a.EntityId,
                EntityDescription = a.EntityDescription,
                Username = a.Username,
                Details = a.Details,
                Reason = a.Reason,
                Timestamp = a.Timestamp
            }).ToList()
        };

        return Ok(result);
    }

    private int? GetCurrentUserId()
    {
        var claim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return int.TryParse(claim, out var id) ? id : null;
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

    private static UserPermissions MapFromDto(UserPermissionsDto d) => new()
    {
        CanViewDashboard = d.CanViewDashboard,
        CanUseQuickSale = d.CanUseQuickSale,
        CanViewProducts = d.CanViewProducts,
        CanEditProducts = d.CanEditProducts,
        CanDeleteProducts = d.CanDeleteProducts,
        CanViewCategories = d.CanViewCategories,
        CanEditCategories = d.CanEditCategories,
        CanDeleteCategories = d.CanDeleteCategories,
        CanViewWarehouses = d.CanViewWarehouses,
        CanEditWarehouses = d.CanEditWarehouses,
        CanDeleteWarehouses = d.CanDeleteWarehouses,
        CanViewStockMovements = d.CanViewStockMovements,
        CanCreateStockMovements = d.CanCreateStockMovements,
        CanViewReports = d.CanViewReports,
        CanViewAdvancedReports = d.CanViewAdvancedReports,
        CanImportData = d.CanImportData,
        CanManageSettings = d.CanManageSettings,
        CanViewSettingsProfile = d.CanViewSettingsProfile,
        CanAccessSettingsCompany = d.CanAccessSettingsCompany,
        CanAccessSettingsGeneral = d.CanAccessSettingsGeneral,
        CanAccessSettingsMenu = d.CanAccessSettingsMenu,
        CanAccessSettingsTelegram = d.CanAccessSettingsTelegram,
        CanManageCompanyProfile = d.CanManageCompanyProfile,
        CanViewEInvoice = d.CanViewEInvoice,
        CanSendEInvoice = d.CanSendEInvoice,
        CanCancelEInvoice = d.CanCancelEInvoice,
        CanViewCustomers = d.CanViewCustomers,
        CanEditCustomers = d.CanEditCustomers,
        CanDeleteCustomers = d.CanDeleteCustomers,
        CanViewSalesOrders = d.CanViewSalesOrders,
        CanCreateSalesOrders = d.CanCreateSalesOrders,
        CanConfirmSalesOrders = d.CanConfirmSalesOrders,
        CanViewSalesOrderPricing = d.CanViewSalesOrderPricing,
        CanManageSalesOrderFulfillment = d.CanManageSalesOrderFulfillment,
        CanCancelSalesOrders = d.CanCancelSalesOrders,
        CanViewInvoices = d.CanViewInvoices,
        CanCreateInvoices = d.CanCreateInvoices,
        CanIssueInvoices = d.CanIssueInvoices,
        CanCancelInvoices = d.CanCancelInvoices,
        CanExportReports = d.CanExportReports,
        CanManageUsers = d.CanManageUsers,
        CanViewActivityLogs = d.CanViewActivityLogs,
        CanViewNotifications = d.CanViewNotifications,
        CanUseGlobalSearch = d.CanUseGlobalSearch
    };
}
