using System.Text.Json;

namespace EstokDemo.Core.Entities;

public enum UserRole
{
    Admin = 1,
    User = 2,
    Sales = 3,
    SeniorSales = 4,
    Warehouse = 5,
    SeniorWarehouse = 6
}

public class UserPermissions
{
    public bool CanViewDashboard { get; set; } = true;
    public bool CanUseQuickSale { get; set; } = false;
    public bool CanViewProducts { get; set; } = true;
    public bool CanEditProducts { get; set; } = false;
    public bool CanDeleteProducts { get; set; } = false;
    public bool CanViewCategories { get; set; } = true;
    public bool CanEditCategories { get; set; } = false;
    public bool CanDeleteCategories { get; set; } = false;
    public bool CanViewWarehouses { get; set; } = true;
    public bool CanEditWarehouses { get; set; } = false;
    public bool CanDeleteWarehouses { get; set; } = false;
    public bool CanViewStockMovements { get; set; } = true;
    public bool CanCreateStockMovements { get; set; } = false;
    public bool CanViewReports { get; set; } = false;
    public bool CanViewAdvancedReports { get; set; } = false;
    public bool CanImportData { get; set; } = false;
    public bool CanManageSettings { get; set; } = false;

    /// <summary>Ayarlar &gt; Profilim sekmesi (tema/dil vb.).</summary>
    public bool CanViewSettingsProfile { get; set; } = true;
    public bool CanAccessSettingsCompany { get; set; }
    public bool CanAccessSettingsGeneral { get; set; }
    public bool CanAccessSettingsMenu { get; set; }
    public bool CanAccessSettingsTelegram { get; set; }
    public bool CanManageCompanyProfile { get; set; }
    public bool CanViewEInvoice { get; set; }
    public bool CanSendEInvoice { get; set; }
    public bool CanCancelEInvoice { get; set; }

    // Satış izinleri
    public bool CanViewCustomers { get; set; } = false;
    public bool CanEditCustomers { get; set; } = false;
    public bool CanViewSalesOrders { get; set; } = false;
    public bool CanCreateSalesOrders { get; set; } = false;
    public bool CanConfirmSalesOrders { get; set; } = false;
    /// <summary>Depo rolleri siparis tutarlarini gormemeli; varsayılan true.</summary>
    public bool CanViewSalesOrderPricing { get; set; } = true;
    /// <summary>Kargo/hazırlık adımı (fulfillment) güncelleme.</summary>
    public bool CanManageSalesOrderFulfillment { get; set; }
    public bool CanCancelSalesOrders { get; set; } = false;
    public bool CanViewInvoices { get; set; } = false;
    public bool CanCreateInvoices { get; set; } = false;
    public bool CanIssueInvoices { get; set; } = false;
    public bool CanCancelInvoices { get; set; } = false;
    public bool CanDeleteCustomers { get; set; } = false;
    public bool CanExportReports { get; set; } = false;
    public bool CanViewActivityLogs { get; set; } = false;
    public bool CanManageUsers { get; set; } = false;
    public bool CanViewNotifications { get; set; } = true;
    public bool CanUseGlobalSearch { get; set; } = true;

    public static UserPermissions FullAccess() => new()
    {
        CanViewDashboard = true, CanUseQuickSale = true,
        CanViewProducts = true, CanEditProducts = true, CanDeleteProducts = true,
        CanViewCategories = true, CanEditCategories = true, CanDeleteCategories = true,
        CanViewWarehouses = true, CanEditWarehouses = true, CanDeleteWarehouses = true,
        CanViewStockMovements = true, CanCreateStockMovements = true,
        CanViewReports = true, CanViewAdvancedReports = true,
        CanImportData = true, CanManageSettings = true,
        CanViewSettingsProfile = true, CanAccessSettingsCompany = true,
        CanAccessSettingsGeneral = true, CanAccessSettingsMenu = true, CanAccessSettingsTelegram = true,
        CanManageCompanyProfile = true, CanViewEInvoice = true, CanSendEInvoice = true, CanCancelEInvoice = true,
        CanViewCustomers = true, CanEditCustomers = true,
        CanViewSalesOrders = true, CanCreateSalesOrders = true, CanConfirmSalesOrders = true, CanCancelSalesOrders = true,
        CanViewSalesOrderPricing = true, CanManageSalesOrderFulfillment = true,
        CanViewInvoices = true, CanCreateInvoices = true, CanIssueInvoices = true, CanCancelInvoices = true,
        CanDeleteCustomers = true, CanExportReports = true, CanViewActivityLogs = true, CanManageUsers = true,
        CanViewNotifications = true, CanUseGlobalSearch = true
    };

    public static UserPermissions DefaultUser() => new()
    {
        CanViewSettingsProfile = true
    };

    public static UserPermissions SalesTeam() => new()
    {
        CanViewDashboard = true,
        CanUseQuickSale = true,
        CanViewProducts = true,
        CanViewCategories = true,
        CanViewWarehouses = true,
        CanViewStockMovements = true,
        CanViewCustomers = true, CanEditCustomers = true,
        CanViewSalesOrders = true, CanCreateSalesOrders = true,
        CanViewInvoices = true, CanCreateInvoices = true, CanIssueInvoices = true,
        CanViewReports = true,
        CanViewNotifications = true, CanUseGlobalSearch = true,
        CanViewSettingsProfile = true
    };

    public static UserPermissions SeniorSalesTeam() => new()
    {
        CanViewDashboard = true,
        CanUseQuickSale = true,
        CanViewProducts = true,
        CanViewCategories = true,
        CanViewWarehouses = true,
        CanViewStockMovements = true,
        CanViewReports = true,
        CanViewCustomers = true, CanEditCustomers = true,
        // GÜV-04: sipariş onayı Kıdemli Satış'ta (Shared şablonuyla aynı).
        CanViewSalesOrders = true, CanCreateSalesOrders = true, CanConfirmSalesOrders = true, CanCancelSalesOrders = true,
        CanViewInvoices = true, CanCreateInvoices = true, CanIssueInvoices = true, CanCancelInvoices = true,
        CanExportReports = true, CanViewNotifications = true, CanUseGlobalSearch = true,
        CanViewSettingsProfile = true
    };

    public static UserPermissions WarehouseTeam() => new()
    {
        CanViewDashboard = true,
        CanViewProducts = true,
        CanViewCategories = true,
        CanViewWarehouses = true,
        CanEditWarehouses = true,
        CanViewStockMovements = true,
        CanCreateStockMovements = true,
        CanViewReports = true,
        CanViewSalesOrders = true,
        CanViewSalesOrderPricing = false,
        CanManageSalesOrderFulfillment = true,
        CanViewNotifications = true, CanUseGlobalSearch = true,
        CanViewSettingsProfile = true
    };

    public static UserPermissions SeniorWarehouseTeam() => new()
    {
        CanViewDashboard = true,
        CanViewProducts = true, CanEditProducts = true,
        CanViewCategories = true, CanEditCategories = true, CanDeleteCategories = true,
        CanViewWarehouses = true, CanEditWarehouses = true, CanDeleteWarehouses = true,
        CanViewStockMovements = true, CanCreateStockMovements = true,
        CanViewReports = true, CanViewAdvancedReports = true,
        CanExportReports = true,
        CanViewSalesOrders = true,
        CanConfirmSalesOrders = true,
        CanViewSalesOrderPricing = false,
        CanManageSalesOrderFulfillment = true,
        CanViewNotifications = true, CanUseGlobalSearch = true,
        CanViewSettingsProfile = true
    };
}

public class User
{
    public int Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public string? TelegramChatId { get; set; }
    public bool TelegramNotificationsEnabled { get; set; }
    public string PasswordHash { get; set; } = string.Empty;
    public UserRole Role { get; set; } = UserRole.User;
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
    public DateTime? LastLoginAt { get; set; }
    public int? CreatedById { get; set; }
    public string? PermissionsJson { get; set; }

    /// <summary>
    /// GÜV-02 / GÜV-03: access token'a gömülür; pasifleştirme, rol/izin ve şifre değişikliğinde yenilenir.
    /// API her istekte (kısa önbellekle) karşılaştırır; eski token anında geçersiz olur.
    /// </summary>
    public string SecurityStamp { get; set; } = NewSecurityStamp();

    // Navigation properties
    public User? CreatedBy { get; set; }
    public ICollection<StockMovement> StockMovements { get; set; } = new List<StockMovement>();

    public UserPermissions GetPermissions()
    {
        if (Role == UserRole.Admin)
            return UserPermissions.FullAccess();

        if (string.IsNullOrEmpty(PermissionsJson))
        {
            return Role switch
            {
                UserRole.Sales => UserPermissions.SalesTeam(),
                UserRole.SeniorSales => UserPermissions.SeniorSalesTeam(),
                UserRole.Warehouse => UserPermissions.WarehouseTeam(),
                UserRole.SeniorWarehouse => UserPermissions.SeniorWarehouseTeam(),
                _ => UserPermissions.DefaultUser()
            };
        }

        try
        {
            using var doc = JsonDocument.Parse(PermissionsJson);
            var root = doc.RootElement;
            var perms = JsonSerializer.Deserialize<UserPermissions>(PermissionsJson)
                        ?? UserPermissions.DefaultUser();

            // Eski kayıtlarda alan yoksa: profil sekmesi açık kabul (yeni bayrak öncesi davranış)
            if (root.ValueKind == JsonValueKind.Object
                && !root.TryGetProperty(nameof(UserPermissions.CanViewSettingsProfile), out _))
            {
                perms.CanViewSettingsProfile = true;
            }

            return perms;
        }
        catch (JsonException)
        {
            return UserPermissions.DefaultUser();
        }
    }

    public void SetPermissions(UserPermissions permissions)
    {
        PermissionsJson = JsonSerializer.Serialize(permissions);
    }

    public void RotateSecurityStamp() => SecurityStamp = NewSecurityStamp();

    private static string NewSecurityStamp() => Guid.NewGuid().ToString("N");
}

