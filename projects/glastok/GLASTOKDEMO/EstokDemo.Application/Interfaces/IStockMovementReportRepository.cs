using EstokDemo.Application.DTOs;

namespace EstokDemo.Application.Interfaces;

/// <summary>
/// Report-specific interface for StockMovement repository
/// Returns DTOs directly for report generation
/// </summary>
public interface IStockMovementReportRepository
{
    /// <summary>Gün başına toplamlar (en fazla aralıktaki gün sayısı kadar satır).</summary>
    /// <param name="start">İlk Türkiye günü (yalnızca tarih kısmı kullanılır).</param>
    /// <param name="end">Son Türkiye günü (dahil).</param>
    Task<IReadOnlyList<SalesTrendReportDto>> GetSalesTrendsAsync(
        DateTime start,
        DateTime end,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<TopSellingProductDto>> GetTopSellingProductsAsync(
        DateTime start,
        DateTime end,
        int top,
        CancellationToken cancellationToken);

    Task<PagedResultDto<ProfitabilityReportDto>> GetProfitabilityReportAsync(
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken);
}
