using EstokDemo.Application.DTOs;

namespace EstokDemo.Application.Interfaces;

/// <summary>
/// Report-specific interface for StockLevel repository
/// Returns DTOs directly for report generation
/// </summary>
public interface IStockLevelReportRepository
{
    Task<PagedResultDto<StockReportDto>> GetStockLevelsAsync(
        int pageNumber,
        int pageSize,
        int? warehouseId,
        string? search,
        CancellationToken cancellationToken);

    IAsyncEnumerable<StockReportDto> StreamStockLevelsAsync(
        int? warehouseId,
        string? search,
        CancellationToken cancellationToken);

    Task<PagedResultDto<LowStockReportDto>> GetLowStockAsync(
        int pageNumber,
        int pageSize,
        int? warehouseId,
        string? search,
        CancellationToken cancellationToken);

    Task<PagedResultDto<StockAgingReportDto>> GetStockAgingReportAsync(
        int pageNumber,
        int pageSize,
        int newStockDays,
        int mediumStockDays,
        int oldStockDays,
        int? warehouseId,
        CancellationToken cancellationToken);
}
