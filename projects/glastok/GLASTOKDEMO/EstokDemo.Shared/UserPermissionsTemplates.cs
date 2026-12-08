using EstokDemo.Shared.DTOs;

namespace EstokDemo.Shared;

/// <summary>
/// Rol varsayılan izin şablonları (Core UserPermissions ile uyumlu).
/// </summary>
public static class UserPermissionsTemplates
{
    public static UserPermissionsDto ForRole(string? role) => role switch
    {
        "Admin" => FullAccess(),
        "Sales" => SalesTeam(),
        "SeniorSales" => SeniorSalesTeam(),
        "Warehouse" => WarehouseTeam(),
        "SeniorWarehouse" => SeniorWarehouseTeam(),
        _ => DefaultUser()
    };

    public static bool HasAnyGrant(UserPermissionsDto d) =>
        d.CanViewDashboard || d.CanUseQuickSale || d.CanViewProducts || d.CanEditProducts
        || d.CanDeleteProducts || d.CanViewCategories || d.CanEditCategories || d.CanDeleteCategories
        || d.CanViewWarehouses || d.CanEditWarehouses || d.CanDeleteWarehouses
        || d.CanViewStockMovements || d.CanCreateStockMovements || d.CanViewReports
        || d.CanViewAdvancedReports || d.CanImportData || d.CanManageSettings
        || d.CanViewSettingsProfile || d.CanAccessSettingsCompany || d.CanAccessSettingsGeneral
        || d.CanAccessSettingsMenu || d.CanAccessSettingsTelegram || d.CanManageCompanyProfile
        || d.CanViewEInvoice || d.CanSendEInvoice || d.CanCancelEInvoice
        || d.CanViewCustomers || d.CanEditCustomers || d.CanDeleteCustomers
        || d.CanViewSalesOrders || d.CanCreateSalesOrders || d.CanConfirmSalesOrders
        || d.CanViewSalesOrderPricing || d.CanManageSalesOrderFulfillment || d.CanCancelSalesOrders
        || d.CanViewInvoices || d.CanCreateInvoices || d.CanIssueInvoices || d.CanCancelInvoices
        || d.CanExportReports || d.CanManageUsers || d.CanViewActivityLogs
        || d.CanViewNotifications || d.CanUseGlobalSearch;

    public static UserPermissionsDto FullAccess() => new()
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

    public static UserPermissionsDto DefaultUser() => new()
    {
        CanViewSettingsProfile = true
    };

    public static UserPermissionsDto SalesTeam() => new()
    {
        CanViewDashboard = true, CanUseQuickSale = true,
        CanViewProducts = true, CanViewCategories = true, CanViewWarehouses = true,
        CanViewStockMovements = true,
        CanViewCustomers = true, CanEditCustomers = true,
        // Business-rule grant (Batch 6 audit #8): satış elemanı kendi oluşturduğu
        // taslak siparişi iptal edebilsin diye CanCancelSalesOrders verildi.
        // Taslak siparişler kullanılabilir/rezerve stoğu düşürdüğünden (Batch 4),
        // iptal yetkisi olmadan satışçı kendi taslağıyla stoğu kalıcı kilitler ve
        // her seferinde admin/senior'a eskale etmek zorunda kalır. CanConfirmSalesOrders
        // bilinçli olarak verilmedi (görev ayrılığı: onay SeniorSales/Admin'de kalır).
        CanViewSalesOrders = true, CanCreateSalesOrders = true, CanCancelSalesOrders = true,
        CanViewSalesOrderPricing = true,
        CanViewInvoices = true, CanCreateInvoices = true, CanIssueInvoices = true,
        CanViewReports = true, CanViewNotifications = true, CanUseGlobalSearch = true,
        CanViewSettingsProfile = true
    };

    public static UserPermissionsDto SeniorSalesTeam() => new()
    {
        CanViewDashboard = true, CanUseQuickSale = true,
        CanViewProducts = true, CanViewCategories = true, CanViewWarehouses = true,
        CanViewStockMovements = true, CanViewReports = true,
        CanViewCustomers = true, CanEditCustomers = true,
        // GÜV-04: sipariş onayı Kıdemli Satış'ta (SalesTeam notundaki görev ayrılığı).
        CanViewSalesOrders = true, CanCreateSalesOrders = true, CanConfirmSalesOrders = true, CanCancelSalesOrders = true,
        CanViewSalesOrderPricing = true,
        CanViewInvoices = true, CanCreateInvoices = true, CanIssueInvoices = true, CanCancelInvoices = true,
        CanExportReports = true, CanViewNotifications = true, CanUseGlobalSearch = true,
        CanViewSettingsProfile = true
    };

    public static UserPermissionsDto WarehouseTeam() => new()
    {
        CanViewDashboard = true,
        CanViewProducts = true, CanViewCategories = true,
        CanViewWarehouses = true, CanEditWarehouses = true,
        CanViewStockMovements = true, CanCreateStockMovements = true,
        CanViewReports = true,
        // GÜV-07: depo rolleri sipariş tutarlarını görmez (Core WarehouseTeam ile aynı).
        CanViewSalesOrders = true, CanViewSalesOrderPricing = false, CanManageSalesOrderFulfillment = true,
        CanViewNotifications = true, CanUseGlobalSearch = true,
        CanViewSettingsProfile = true
    };

    public static UserPermissionsDto SeniorWarehouseTeam() => new()
    {
        CanViewDashboard = true,
        CanViewProducts = true, CanEditProducts = true,
        CanViewCategories = true, CanEditCategories = true, CanDeleteCategories = true,
        CanViewWarehouses = true, CanEditWarehouses = true, CanDeleteWarehouses = true,
        CanViewStockMovements = true, CanCreateStockMovements = true,
        CanViewReports = true, CanViewAdvancedReports = true, CanExportReports = true,
        CanViewSalesOrders = true, CanConfirmSalesOrders = true, CanViewSalesOrderPricing = false,
        CanManageSalesOrderFulfillment = true,
        CanViewNotifications = true, CanUseGlobalSearch = true,
        CanViewSettingsProfile = true
    };
}
