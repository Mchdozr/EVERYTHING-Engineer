using System.ComponentModel.DataAnnotations;

namespace EstokDemo.Shared.DTOs;

public class CreateUserRequest
{
    [Required(ErrorMessage = "Kullanıcı adı zorunludur")]
    [StringLength(50, MinimumLength = 3, ErrorMessage = "Kullanıcı adı 3-50 karakter arasında olmalıdır")]
    [RegularExpression(@"^[a-zA-Z0-9_.\-]{3,50}$", ErrorMessage = "Kullanıcı adı yalnızca harf, rakam, alt çizgi, nokta ve tire içerebilir")]
    public string Username { get; set; } = string.Empty;

    [Required(ErrorMessage = "Email zorunludur")]
    [EmailAddress(ErrorMessage = "Geçerli bir email giriniz")]
    [StringLength(100, ErrorMessage = "Email en fazla 100 karakter olabilir")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Şifre zorunludur")]
    [StringLength(128, MinimumLength = 8, ErrorMessage = "Şifre 8-128 karakter arasında olmalıdır")]
    public string Password { get; set; } = string.Empty;

    [StringLength(20, ErrorMessage = "Rol adı en fazla 20 karakter olabilir")]
    public string Role { get; set; } = "User";
    /// <summary>Stok uyarıları için SMS (opsiyonel).</summary>
    [StringLength(20, ErrorMessage = "Telefon en fazla 20 karakter olabilir")]
    public string? Phone { get; set; }
    public UserPermissionsDto Permissions { get; set; } = new();
}

public class UpdateUserRequest
{
    [Required(ErrorMessage = "Kullanıcı adı zorunludur")]
    [StringLength(50, MinimumLength = 3, ErrorMessage = "Kullanıcı adı 3-50 karakter arasında olmalıdır")]
    [RegularExpression(@"^[a-zA-Z0-9_.\-]{3,50}$", ErrorMessage = "Kullanıcı adı yalnızca harf, rakam, alt çizgi, nokta ve tire içerebilir")]
    public string Username { get; set; } = string.Empty;

    [Required(ErrorMessage = "Email zorunludur")]
    [EmailAddress(ErrorMessage = "Geçerli bir email giriniz")]
    [StringLength(100, ErrorMessage = "Email en fazla 100 karakter olabilir")]
    public string Email { get; set; } = string.Empty;
    /// <summary>Stok uyarıları için SMS (opsiyonel).</summary>
    [StringLength(20, ErrorMessage = "Telefon en fazla 20 karakter olabilir")]
    public string? Phone { get; set; }
    [StringLength(20, ErrorMessage = "Rol adı en fazla 20 karakter olabilir")]
    public string Role { get; set; } = "User";
    public bool IsActive { get; set; } = true;
    public UserPermissionsDto Permissions { get; set; } = new();
}

public class ChangePasswordRequest
{
    [Required(ErrorMessage = "Yeni şifre zorunludur")]
    [StringLength(128, MinimumLength = 6, ErrorMessage = "Şifre 6-128 karakter arasında olmalıdır")]
    public string NewPassword { get; set; } = string.Empty;

    /// <summary>
    /// Mevcut sifre. Admin baska kullanicinin sifresini degistiriyorsa zorunlu degil
    /// ancak ayni kullanicinin kendi sifresi degisiyorsa gerekli.
    /// </summary>
    [StringLength(128, ErrorMessage = "Mevcut şifre en fazla 128 karakter olabilir")]
    public string? CurrentPassword { get; set; }
}

public class UserListDto
{
    public int Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? LastLoginAt { get; set; }
    public string? CreatedByUsername { get; set; }
    public string? Phone { get; set; }
}

public class UserDetailDto
{
    public int Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public DateTime? LastLoginAt { get; set; }
    // CreatedById internal FK — istemcide CreatedByUsername yetiyor, kullanici enumeration'a yardim eden ID sizdirmiyoruz.
    public string? CreatedByUsername { get; set; }
    public string? Phone { get; set; }
    public UserPermissionsDto Permissions { get; set; } = new();
}

public class ActivityLogDto
{
    public int Id { get; set; }
    public string ActionType { get; set; } = string.Empty;
    public string EntityType { get; set; } = string.Empty;
    public int? EntityId { get; set; }
    public string? EntityDescription { get; set; }
    public string Username { get; set; } = string.Empty;
    // UserId/IpAddress sunucu tarafinda incident yanit icin tutulur, istemciye sizdirma.
    public string? Details { get; set; }
    public string? Reason { get; set; }
    public DateTime Timestamp { get; set; }
}

public class ActivityLogFilterRequest
{
    public string? Username { get; set; }
    public string? ActionType { get; set; }
    public string? EntityType { get; set; }
    public DateTime? FromDate { get; set; }
    public DateTime? ToDate { get; set; }
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = 50;
}

public class PagedActivityLogResponse
{
    public List<ActivityLogDto> Items { get; set; } = new();
    public int TotalCount { get; set; }
    public int PageNumber { get; set; }
    public int PageSize { get; set; }
}
