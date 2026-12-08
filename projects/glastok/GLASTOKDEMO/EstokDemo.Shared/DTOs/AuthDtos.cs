using System.ComponentModel.DataAnnotations;

namespace EstokDemo.Shared.DTOs;

/// <summary>
/// Login request DTO
/// </summary>
public class LoginRequest
{
    [Required(ErrorMessage = "Kullanıcı adı zorunludur")]
    [StringLength(50, ErrorMessage = "Kullanıcı adı en fazla 50 karakter olabilir")]
    public string Username { get; set; } = string.Empty;

    // BCrypt is intentionally CPU-bound; without an upper bound an attacker
    // can submit a multi-megabyte password and stall a thread per request.
    [Required(ErrorMessage = "Şifre zorunludur")]
    [StringLength(128, ErrorMessage = "Şifre en fazla 128 karakter olabilir")]
    public string Password { get; set; } = string.Empty;

    public bool RememberMe { get; set; } = false;
}

/// <summary>
/// Login response from API
/// </summary>
public class LoginResponse
{
    public string Token { get; set; } = string.Empty;
    public string? RefreshToken { get; set; }
    public UserInfo User { get; set; } = new();
}

/// <summary>
/// User information returned after login
/// </summary>
public class UserInfo
{
    public int Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public UserPermissionsDto Permissions { get; set; } = new();
}

public class UserPermissionsDto
{
    public bool CanViewDashboard { get; set; } = true;
    public bool CanUseQuickSale { get; set; }
    public bool CanViewProducts { get; set; } = true;
    public bool CanEditProducts { get; set; }
    public bool CanDeleteProducts { get; set; }
    public bool CanViewCategories { get; set; } = true;
    public bool CanEditCategories { get; set; }
    public bool CanDeleteCategories { get; set; }
    public bool CanViewWarehouses { get; set; } = true;
    public bool CanEditWarehouses { get; set; }
    public bool CanDeleteWarehouses { get; set; }
    public bool CanViewStockMovements { get; set; } = true;
    public bool CanCreateStockMovements { get; set; }
    public bool CanViewReports { get; set; }
    public bool CanViewAdvancedReports { get; set; }
    public bool CanImportData { get; set; }
    public bool CanManageSettings { get; set; }
    /// <summary>Ayarlar &gt; Profilim sekmesi.</summary>
    public bool CanViewSettingsProfile { get; set; } = true;
    public bool CanAccessSettingsCompany { get; set; }
    public bool CanAccessSettingsGeneral { get; set; }
    public bool CanAccessSettingsMenu { get; set; }
    public bool CanAccessSettingsTelegram { get; set; }
    public bool CanViewCustomers { get; set; }
    public bool CanEditCustomers { get; set; }
    public bool CanDeleteCustomers { get; set; }
    public bool CanViewSalesOrders { get; set; }
    public bool CanCreateSalesOrders { get; set; }
    public bool CanConfirmSalesOrders { get; set; }
    /// <summary>
    /// Sipariş tutarlarını görme. GÜV-07: varsayılan false (izin verilmedikçe kapalı); satış şablonları
    /// açıkça true verir. Önceki true varsayılanı yüzünden arayüzden açılan depo kullanıcıları tutarları görüyordu.
    /// </summary>
    public bool CanViewSalesOrderPricing { get; set; }
    public bool CanManageSalesOrderFulfillment { get; set; }
    public bool CanCancelSalesOrders { get; set; }
    public bool CanViewInvoices { get; set; }
    public bool CanCreateInvoices { get; set; }
    public bool CanIssueInvoices { get; set; }
    public bool CanCancelInvoices { get; set; }
    public bool CanExportReports { get; set; }
    public bool CanSendEInvoice { get; set; }
    public bool CanCancelEInvoice { get; set; }
    public bool CanViewEInvoice { get; set; }
    public bool CanManageCompanyProfile { get; set; }
    public bool CanManageUsers { get; set; }
    public bool CanViewActivityLogs { get; set; }
    public bool CanViewNotifications { get; set; } = true;
    public bool CanUseGlobalSearch { get; set; } = true;
}
