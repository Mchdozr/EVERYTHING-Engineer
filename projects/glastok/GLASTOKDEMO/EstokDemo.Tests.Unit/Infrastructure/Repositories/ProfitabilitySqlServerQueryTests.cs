using EstokDemo.Infrastructure.Data;
using EstokDemo.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EstokDemo.Tests.Unit.Infrastructure.Repositories;

public sealed class ProfitabilitySqlServerQueryTests
{
    [Fact]
    public void PageQuery_ShouldGroupInvoiceLinesOnceAndOrderByDecimalRevenueOnSqlServer()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(
                "Server=localhost;Database=query-shape;User Id=sa;Password=NotUsed123!;TrustServerCertificate=True")
            .Options;
        using var context = new ApplicationDbContext(options);
        var repository = new StockMovementRepository(context);

        var sql = repository.BuildProfitabilityPageQuery(
                repository.BuildProfitabilityQuery(),
                2,
                25)
            .ToQueryString();

        Assert.Contains("ORDER BY", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("[UnitPrice]", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("float", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("OFFSET", sql, StringComparison.OrdinalIgnoreCase);
        // PRF-03: satışlar tek GROUP BY alt sorgusuyla LEFT JOIN edilir; ürün başına
        // ilişkili alt sorgu (SELECT TOP(1) ...) yoktur. FON-11: kaynak fatura satırları.
        Assert.Contains("LEFT JOIN (", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("GROUP BY", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("TOP(1)", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("[InvoiceItems]", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("[StockMovements]", sql, StringComparison.Ordinal);
    }
}
