using EstokDemo.Core.Domain.ValueObjects;
using EstokDemo.Core.Entities;
using EstokDemo.Infrastructure.Data;
using EstokDemo.Infrastructure.Repositories;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EstokDemo.Tests.Unit.Infrastructure.Repositories;

/// <summary>
/// Fatura tabanlı raporlar gerçek SQL Server'da (FON-11 / PRF-03 / PRF-04). <c>ESTOK_TEST_SQLSERVER</c>
/// ortam değişkeni bir sunucu bağlantı dizesi verirse çalışır; yoksa atlanır.
/// </summary>
public sealed class ReportQueriesSqlServerTests
{
    private static string? ServerConnection => Environment.GetEnvironmentVariable("ESTOK_TEST_SQLSERVER");

    [Fact]
    public async Task InvoiceBasedReports_UseTurkeyDaysAndIssuedSalesOnly()
    {
        if (string.IsNullOrWhiteSpace(ServerConnection))
            return;

        var builder = new SqlConnectionStringBuilder(ServerConnection)
        {
            InitialCatalog = $"EstokReportTest_{Guid.NewGuid():N}"[..40]
        };
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(builder.ConnectionString)
            .Options;

        await using (var setup = new ApplicationDbContext(options))
        {
            await setup.Database.MigrateAsync();
        }

        try
        {
            var day1 = new DateTime(2026, 9, 1);
            int soldId, manualId;
            await using (var seed = new ApplicationDbContext(options))
            {
                var userId = await seed.Users.Select(u => u.Id).FirstAsync();
                var category = new Category { Name = "Rapor" };
                var warehouse = new Warehouse { Name = "Rapor Deposu" };
                var customer = new Customer { Name = "Rapor Müşterisi" };
                var sold = NewProduct("RPR-1", "Bir", category, 10m, stock: 12);
                var manual = NewProduct("RPR-2", "İki", category, 20m, stock: 1);
                var inactive = NewProduct("RPR-3", "Pasif", category, 30m, stock: 0);
                inactive.IsActive = false;
                seed.AddRange(category, warehouse, customer, sold, manual, inactive);
                await seed.SaveChangesAsync();
                soldId = sold.Id;
                manualId = manual.Id;

                Invoice NewInvoice(int number, InvoiceStatus status, DateTime issuedAt, Product product,
                    int quantity, decimal unitPrice, decimal discountRate)
                {
                    var item = new InvoiceItem
                    {
                        ProductId = product.Id,
                        ProductCode = product.Code.Value,
                        ProductName = product.Name,
                        Quantity = quantity,
                        UnitPrice = unitPrice,
                        DiscountRate = discountRate
                    };
                    item.Calculate();
                    return new Invoice
                    {
                        InvoiceNumber = $"RPR-{number:D5}",
                        CustomerId = customer.Id,
                        WarehouseId = warehouse.Id,
                        CreatedByUserId = userId,
                        Status = status,
                        IssueDate = issuedAt,
                        Items = { item }
                    };
                }

                StockMovement NewMovement(Product product, MovementType type, int quantity, DateTime date) => new()
                {
                    ProductId = product.Id,
                    WarehouseId = warehouse.Id,
                    MovementType = type,
                    Quantity = quantity,
                    Date = date
                };

                seed.Invoices.AddRange(
                    // 4 × 10 TL, %10 iskonto → KDV hariç 36 TL (liste fiyatı × adet = 40 değil).
                    NewInvoice(1, InvoiceStatus.Issued, day1.AddHours(8), sold, 4, 10m, 10m),
                    NewInvoice(2, InvoiceStatus.Cancelled, day1.AddHours(9), sold, 50, 10m, 0m),
                    NewInvoice(3, InvoiceStatus.Draft, day1.AddHours(9), sold, 40, 10m, 0m),
                    // 1 Eylül 22:30 UTC = 2 Eylül 01:30 Türkiye; liste fiyatının üstünde satış.
                    NewInvoice(4, InvoiceStatus.Issued, day1.AddHours(22.5), manual, 3, 25m, 0m),
                    NewInvoice(5, InvoiceStatus.Issued, day1.AddHours(10), inactive, 1000, 30m, 0m));
                seed.StockMovements.AddRange(
                    NewMovement(sold, MovementType.In, 20, day1.AddHours(6)),
                    NewMovement(sold, MovementType.Sale, 4, day1.AddHours(8)),
                    NewMovement(manual, MovementType.Out, 7, day1.AddHours(9)),
                    NewMovement(manual, MovementType.Sale, 3, day1.AddHours(22.5)));
                await seed.SaveChangesAsync();
            }

            await using var context = new ApplicationDbContext(options);
            var repository = new StockMovementRepository(context);

            var firstDayTop = await repository.GetTopSellingProductsAsync(day1, day1, 10, CancellationToken.None);
            var top = Assert.Single(firstDayTop);
            Assert.Equal((soldId, 4, 36m, 1), (top.ProductId, top.TotalSold, top.TotalRevenue, top.MovementCount));

            var secondDayTop = await repository.GetTopSellingProductsAsync(
                day1.AddDays(1), day1.AddDays(1), 10, CancellationToken.None);
            Assert.Equal((manualId, 3, 75m), (Assert.Single(secondDayTop).ProductId, secondDayTop[0].TotalSold, secondDayTop[0].TotalRevenue));

            // Günlük toplamlar: pasif ürünün satışı da o günün cirosudur; iptal/taslak sayılmaz.
            var trend = await repository.GetSalesTrendsAsync(day1, day1.AddDays(1), CancellationToken.None);
            Assert.Collection(
                trend,
                row =>
                {
                    Assert.Equal(day1, row.Date);
                    Assert.Equal((3, 20, 11), (row.TotalMovements, row.InQuantity, row.OutQuantity));
                    Assert.Equal((1004, 30036m, 2), (row.TotalQuantity, row.TotalValue, row.InvoiceCount));
                },
                row =>
                {
                    Assert.Equal(day1.AddDays(1), row.Date);
                    Assert.Equal((1, 0, 3), (row.TotalMovements, row.InQuantity, row.OutQuantity));
                    Assert.Equal((3, 75m, 1), (row.TotalQuantity, row.TotalValue, row.InvoiceCount));
                });

            var profitability = await repository.GetProfitabilityReportAsync(1, 10, CancellationToken.None);
            Assert.Equal(2, profitability.TotalCount);
            Assert.Collection(
                profitability.Items,
                row => Assert.Equal((manualId, 3, 75m, 25m, 20m),
                    (row.ProductId, row.TotalSold, row.TotalRevenue, row.AveragePrice, row.StockValue)),
                row => Assert.Equal((soldId, 4, 36m, 9m, 120m),
                    (row.ProductId, row.TotalSold, row.TotalRevenue, row.AveragePrice, row.StockValue)));
        }
        finally
        {
            await using var cleanup = new ApplicationDbContext(options);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }

    private static Product NewProduct(string code, string name, Category category, decimal price, int stock) => new()
    {
        Code = code,
        Name = name,
        Category = category,
        UnitPrice = Money.CreateTurkishLira(price),
        StockQuantity = stock,
        MinStockLevel = 0,
        IsActive = true
    };
}
