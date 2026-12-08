using EstokDemo.Application.DTOs;

namespace EstokDemo.Application.Services;

public interface IDashboardService
{
    Task<DashboardSummaryDto> GetSummaryAsync(
        DashboardPermissions permissions,
        CancellationToken cancellationToken = default);
}

public readonly record struct DashboardPermissions(
    bool CanViewProducts,
    bool CanViewWarehouses,
    bool CanViewCategories,
    bool CanViewReports,
    bool CanViewStockMovements)
{
    public static DashboardPermissions All { get; } = new(true, true, true, true, true);
}
