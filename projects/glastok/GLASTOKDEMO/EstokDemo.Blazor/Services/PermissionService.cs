using System.Security.Claims;
using System.Text.Json;
using EstokDemo.Shared;
using EstokDemo.Shared.DTOs;
using Microsoft.AspNetCore.Components.Authorization;

namespace EstokDemo.Blazor.Services;

public class PermissionService : IDisposable
{
    private readonly AuthenticationStateProvider _authStateProvider;
    private readonly CircuitAuthGate _circuitAuthGate;
    private UserPermissionsDto? _permissions;
    private bool _isAdmin;

    // CONCURRENCY: Cache the in-flight initialization Task so concurrent callers
    // share one auth-state lookup. Prior to this fix, two components hitting
    // OnInitializedAsync in parallel both awaited the JS-interop auth state and
    // both wrote _isAdmin/_permissions; if one resolved as anonymous (e.g. mid
    // login transition) and the other as authenticated, final state was
    // order-dependent and could leave HasPermission stale.
    private Task? _initTask;
    private readonly object _initLock = new();
    private int _generation;

    /// <summary>Admin rolü veya izin önbelleği hazır.</summary>
    public bool IsInitialized => _isAdmin || _permissions is not null;

    public bool IsAdmin => _isAdmin;

    public event Action? PermissionsChanged;

    public PermissionService(AuthenticationStateProvider authStateProvider, CircuitAuthGate circuitAuthGate)
    {
        _authStateProvider = authStateProvider;
        _circuitAuthGate = circuitAuthGate;

        // STALE-CACHE FIX: Re-initialize on auth state changes (login / logout /
        // token refresh) so HasPermission reflects the current token's claims.
        _authStateProvider.AuthenticationStateChanged += OnAuthenticationStateChanged;
    }

    public Task InitializeAsync()
    {
        lock (_initLock)
        {
            // Auth notify sırasında tamamlanan ama generation uyuşmayan init görevi
            // IsCompletedSuccessfully kalır; izinler null kalır — yeniden çalıştır.
            if (IsInitialized && _initTask is { IsCompletedSuccessfully: true })
                return _initTask;

            _initTask = InitializeCoreAsync();
            return _initTask;
        }
    }

    private async Task InitializeCoreAsync()
    {
        int generation;
        lock (_initLock)
        {
            generation = _generation;
        }

        await _circuitAuthGate.EnsureReadyAsync();
        var authState = await _authStateProvider.GetAuthenticationStateAsync();
        var user = authState.User;

        bool isAdmin;
        UserPermissionsDto permissions;

        if (user.Identity?.IsAuthenticated != true)
        {
            lock (_initLock)
            {
                if (generation == _generation)
                {
                    _isAdmin = false;
                    _permissions = null;
                    _initTask = null;
                }
            }

            return;
        }

        isAdmin = user.IsInRole(Roles.Admin);

        if (isAdmin)
        {
            permissions = BuildAdminPermissions();
        }
        else
        {
            UserPermissionsDto? parsed = null;
            var permissionsClaim = user.FindFirst("permissions")?.Value;
            if (!string.IsNullOrWhiteSpace(permissionsClaim))
            {
                try
                {
                    parsed = JsonSerializer.Deserialize<UserPermissionsDto>(permissionsClaim);
                }
                catch
                {
                    parsed = null;
                }
            }

            permissions = parsed ?? new UserPermissionsDto();

            if (user.IsInRole(Roles.Warehouse) || user.IsInRole(Roles.SeniorWarehouse))
                permissions.CanViewSalesOrderPricing = false;
        }

        bool publish;
        lock (_initLock)
        {
            publish = generation == _generation;
            if (publish)
            {
                _isAdmin = isAdmin;
                _permissions = permissions;
            }
        }

        if (publish)
            PermissionsChanged?.Invoke();
    }

    /// <summary>
    /// Invalidate cached permissions. Triggered automatically by
    /// AuthenticationStateChanged so the next HasPermission call re-resolves
    /// against the current (possibly refreshed) JWT.
    /// </summary>
    public void Reset()
    {
        lock (_initLock)
        {
            _generation++;
            _initTask = null;
            _permissions = null;
            _isAdmin = false;
        }
    }

    private void OnAuthenticationStateChanged(Task<AuthenticationState> authStateTask)
    {
        Reset();
        _ = ReinitializeAfterAuthChangeAsync(authStateTask);
    }

    private async Task ReinitializeAfterAuthChangeAsync(Task<AuthenticationState> authStateTask)
    {
        try
        {
            await authStateTask.ConfigureAwait(false);
        }
        catch
        {
            return;
        }

        try
        {
            await InitializeAsync().ConfigureAwait(false);
        }
        catch
        {
            // Auth geçişinde ikinci init başarısız olursa bir sonraki sayfa yüklemesi yeniden dener.
        }
    }

    public bool HasPermission(Func<UserPermissionsDto, bool> check)
    {
        if (_isAdmin)
            return true;

        if (_permissions is null)
            return false;

        return check(_permissions);
    }

    public void Dispose()
    {
        _authStateProvider.AuthenticationStateChanged -= OnAuthenticationStateChanged;
        GC.SuppressFinalize(this);
    }

    private static UserPermissionsDto BuildDenyAllPermissions() => new()
    {
        CanViewDashboard = false,
        CanUseQuickSale = false,
        CanViewProducts = false,
        CanEditProducts = false,
        CanDeleteProducts = false,
        CanViewCategories = false,
        CanEditCategories = false,
        CanDeleteCategories = false,
        CanViewWarehouses = false,
        CanEditWarehouses = false,
        CanDeleteWarehouses = false,
        CanViewStockMovements = false,
        CanCreateStockMovements = false,
        CanViewReports = false,
        CanViewAdvancedReports = false,
        CanImportData = false,
        CanManageSettings = false,
        CanViewSettingsProfile = false,
        CanAccessSettingsCompany = false,
        CanAccessSettingsGeneral = false,
        CanAccessSettingsMenu = false,
        CanAccessSettingsTelegram = false,
        CanViewCustomers = false,
        CanEditCustomers = false,
        CanDeleteCustomers = false,
        CanViewSalesOrders = false,
        CanCreateSalesOrders = false,
        CanConfirmSalesOrders = false,
        CanViewSalesOrderPricing = false,
        CanManageSalesOrderFulfillment = false,
        CanCancelSalesOrders = false,
        CanViewInvoices = false,
        CanCreateInvoices = false,
        CanIssueInvoices = false,
        CanCancelInvoices = false,
        CanExportReports = false,
        CanSendEInvoice = false,
        CanCancelEInvoice = false,
        CanViewEInvoice = false,
        CanManageCompanyProfile = false,
        CanManageUsers = false,
        CanViewActivityLogs = false,
        CanViewNotifications = false,
        CanUseGlobalSearch = false
    };

    private static UserPermissionsDto BuildAdminPermissions() => new()
    {
        CanViewDashboard = true,
        CanUseQuickSale = true,
        CanViewProducts = true,
        CanEditProducts = true,
        CanDeleteProducts = true,
        CanViewCategories = true,
        CanEditCategories = true,
        CanDeleteCategories = true,
        CanViewWarehouses = true,
        CanEditWarehouses = true,
        CanDeleteWarehouses = true,
        CanViewStockMovements = true,
        CanCreateStockMovements = true,
        CanViewReports = true,
        CanViewAdvancedReports = true,
        CanImportData = true,
        CanManageSettings = true,
        CanViewSettingsProfile = true,
        CanAccessSettingsCompany = true,
        CanAccessSettingsGeneral = true,
        CanAccessSettingsMenu = true,
        CanAccessSettingsTelegram = true,
        CanViewCustomers = true,
        CanEditCustomers = true,
        CanDeleteCustomers = true,
        CanViewSalesOrders = true,
        CanCreateSalesOrders = true,
        CanConfirmSalesOrders = true,
        CanViewSalesOrderPricing = true,
        CanManageSalesOrderFulfillment = true,
        CanCancelSalesOrders = true,
        CanViewInvoices = true,
        CanCreateInvoices = true,
        CanIssueInvoices = true,
        CanCancelInvoices = true,
        CanExportReports = true,
        CanSendEInvoice = true,
        CanCancelEInvoice = true,
        CanViewEInvoice = true,
        CanManageCompanyProfile = true,
        CanManageUsers = true,
        CanViewActivityLogs = true,
        CanViewNotifications = true,
        CanUseGlobalSearch = true
    };
}
