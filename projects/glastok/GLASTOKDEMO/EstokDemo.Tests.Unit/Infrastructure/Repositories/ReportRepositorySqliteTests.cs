using System.Data.Common;
using EstokDemo.Core.Entities;
using EstokDemo.Infrastructure.Data;
using EstokDemo.Infrastructure.Repositories;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace EstokDemo.Tests.Unit.Infrastructure.Repositories;

public sealed class ReportRepositorySqliteTests : IDisposable
{
    private readonly SqliteConnection connection;
    private readonly ApplicationDbContext context;
    private readonly CommandCaptureInterceptor interceptor = new();

    public ReportRepositorySqliteTests()
    {
        connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        context = new ApplicationDbContext(
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlite(connection)
                .AddInterceptors(interceptor, new SqliteDecimalSumInterceptor())
                .Options);
        CreateSchema();
    }

    [Fact]
    public async Task StockLevels_ShouldFilterWarehouseAndPageInSql()
    {
        await SeedAsync();
        interceptor.Commands.Clear();

        var result = await new StockLevelRepository(context)
            .GetStockLevelsAsync(1, 1, 1, "P-1", CancellationToken.None);

        Assert.Single(result.Items);
        Assert.Equal(1, result.TotalCount);
        Assert.Equal(2, interceptor.Commands.Count);
        Assert.Contains("LIMIT", interceptor.Commands[1], StringComparison.OrdinalIgnoreCase);
        Assert.Contains("WarehouseId", interceptor.Commands[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task LowStock_ShouldReturnNullWarehouseWhenNoActiveWarehouseExists()
    {
        await context.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO Categories (Id, Name, IsActive) VALUES (1, 'Kategori', 1);
            INSERT INTO Products
                (Id, Code, Name, CategoryId, UnitPrice, StockQuantity, MinStockLevel, IsActive)
            VALUES (1, 'NO-WH', 'Deposuz', 1, 10, 0, 5, 1);
            """);

        interceptor.Commands.Clear();
        var result = await new StockLevelRepository(context)
            .GetLowStockAsync(1, 20, null, null, CancellationToken.None);

        var item = Assert.Single(result.Items);
        Assert.Null(item.WarehouseId);
        Assert.Equal("Depo Yok", item.WarehouseName);
        Assert.Equal(2, interceptor.Commands.Count);
        Assert.Contains("LIMIT", interceptor.Commands[1], StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task LowStock_WarehouseFilter_ShouldTreatMissingSelectedWarehouseAsZero()
    {
        await SeedAsync();

        var result = await new StockLevelRepository(context)
            .GetLowStockAsync(1, 20, 2, null, CancellationToken.None);

        var item = Assert.Single(result.Items);
        Assert.Equal(2, item.ProductId);
        Assert.Equal(2, item.WarehouseId);
        Assert.Equal(0, item.CurrentStock);
        Assert.Equal(5, item.Deficit);
    }

    [Fact]
    public async Task StockAging_ShouldUseTransferAndSignedAdjustmentDirections()
    {
        await SeedAsync();
        var transferDate = DateTime.UtcNow.AddDays(-4);
        var adjustmentDate = DateTime.UtcNow.AddDays(-2);
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO StockMovements (Id, ProductId, WarehouseId, DestinationWarehouseId, MovementType, Quantity, QuantityDelta, Date) VALUES (1, 1, 1, 2, {(int)MovementType.Transfer}, 3, NULL, {transferDate})");
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO StockMovements (Id, ProductId, WarehouseId, DestinationWarehouseId, MovementType, Quantity, QuantityDelta, Date) VALUES (2, 1, 2, NULL, {(int)MovementType.Adjustment}, 2, 2, {adjustmentDate})");

        interceptor.Commands.Clear();
        var result = await new StockLevelRepository(context)
            .GetStockAgingReportAsync(1, 20, 30, 90, 180, null, CancellationToken.None);

        var source = Assert.Single(result.Items, item => item.ProductId == 1 && item.WarehouseId == 1);
        var destination = Assert.Single(result.Items, item => item.ProductId == 1 && item.WarehouseId == 2);
        Assert.Equal(transferDate, source.LastOutDate);
        Assert.Equal(adjustmentDate, destination.LastInDate);
        Assert.Equal(2, interceptor.Commands.Count);
        Assert.Contains("UNION ALL", interceptor.Commands[1], StringComparison.OrdinalIgnoreCase);
        Assert.Contains("LIMIT", interceptor.Commands[1], StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Profitability_ShouldTranslateMoneyProjectionAndPage()
    {
        await SeedAsync();
        await AddInvoiceAsync(1, new DateTime(2026, 9, 1, 10, 0, 0), InvoiceStatus.Issued, (1, 4, 40m), (2, 3, 60m));

        interceptor.Commands.Clear();
        var result = await new StockMovementRepository(context)
            .GetProfitabilityReportAsync(1, 1, CancellationToken.None);

        Assert.Single(result.Items);
        Assert.Equal(2, result.TotalCount);
        Assert.Equal(2, result.Items[0].ProductId);
        Assert.Equal(60m, result.Items[0].TotalRevenue);
        Assert.Equal(2, interceptor.Commands.Count);
        // PRF-03: satışlar tek GROUP BY ile toplanıp LEFT JOIN edilir; ürün başına alt sorgu yok.
        Assert.Contains("LEFT JOIN", interceptor.Commands[1], StringComparison.OrdinalIgnoreCase);
        Assert.Contains("GROUP BY", interceptor.Commands[1], StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("LIMIT 1", interceptor.Commands[1], StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ORDER BY", interceptor.Commands[1], StringComparison.OrdinalIgnoreCase);
        Assert.Contains("LIMIT", interceptor.Commands[1], StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Profitability_ShouldUseInvoiceAmountsNotListPriceOrManualOut()
    {
        await SeedAsync();
        // Ürün 1 liste fiyatı 10; %10 iskontoyla 4 adet = 36 TL (KDV hariç). Manuel çıkış ve
        // iptal/taslak faturalar satış sayılmaz.
        await AddInvoiceAsync(1, new DateTime(2026, 9, 1, 10, 0, 0), InvoiceStatus.Issued, (1, 4, 36m));
        await AddInvoiceAsync(2, new DateTime(2026, 9, 1, 11, 0, 0), InvoiceStatus.Cancelled, (1, 50, 500m));
        await AddInvoiceAsync(3, new DateTime(2026, 9, 1, 12, 0, 0), InvoiceStatus.Draft, (1, 40, 400m));
        await AddMovementAsync(1, 1, MovementType.Out, 500, new DateTime(2026, 9, 1, 13, 0, 0));

        var result = await new StockMovementRepository(context)
            .GetProfitabilityReportAsync(1, 20, CancellationToken.None);

        var product = Assert.Single(result.Items, row => row.ProductId == 1);
        Assert.Equal(4, product.TotalSold);
        Assert.Equal(36m, product.TotalRevenue);
        Assert.Equal(9m, product.AveragePrice);
        Assert.Equal(10m, product.UnitPrice);
        Assert.Equal(120m, product.StockValue);
        var unsold = Assert.Single(result.Items, row => row.ProductId == 2);
        Assert.Equal(0, unsold.TotalSold);
        Assert.Equal(0m, unsold.TotalRevenue);
        Assert.DoesNotContain(result.Items, row => row.ProductId == 3);
    }

    [Fact]
    public async Task StockExport_ShouldStreamWithSingleSqlCommand()
    {
        await SeedAsync();
        interceptor.Commands.Clear();
        var rows = new List<EstokDemo.Application.DTOs.StockReportDto>();

        await foreach (var row in new StockLevelRepository(context)
            .StreamStockLevelsAsync(1, null, CancellationToken.None))
        {
            rows.Add(row);
        }

        Assert.Equal(2, rows.Count);
        Assert.Single(interceptor.Commands);
        Assert.DoesNotContain("LIMIT", interceptor.Commands[0], StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("COUNT", interceptor.Commands[0], StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task LongSearch_ShouldNotThrowProductCodeValidation()
    {
        await SeedAsync();
        var search = new string('x', 75);

        var result = await new StockLevelRepository(context)
            .GetStockLevelsAsync(1, 20, null, search, CancellationToken.None);

        Assert.Empty(result.Items);
    }

    [Fact]
    public async Task TopSelling_ShouldFilterInactiveProductsBeforeTake()
    {
        await SeedAsync();
        await AddInvoiceAsync(1, new DateTime(2026, 9, 1, 10, 0, 0), InvoiceStatus.Issued,
            (3, 1000, 30000m), (1, 10, 100m), (2, 5, 100m));

        var result = await new StockMovementRepository(context).GetTopSellingProductsAsync(
            new DateTime(2026, 9, 1),
            new DateTime(2026, 9, 1),
            2,
            CancellationToken.None);

        Assert.Equal(2, result.Count);
        Assert.DoesNotContain(result, row => row.ProductId == 3);
    }

    [Fact]
    public async Task TopSelling_ShouldCountIssuedSalesInvoiceLinesOnly()
    {
        await SeedAsync();
        await AddInvoiceAsync(1, new DateTime(2026, 9, 1, 10, 0, 0), InvoiceStatus.Issued, (1, 10, 90m), (1, 2, 20m));
        await AddInvoiceAsync(2, new DateTime(2026, 9, 1, 11, 0, 0), InvoiceStatus.Cancelled, (2, 50, 1000m));
        await AddInvoiceAsync(3, new DateTime(2026, 9, 1, 12, 0, 0), InvoiceStatus.Draft, (2, 40, 800m));
        await AddInvoiceAsync(4, new DateTime(2026, 9, 1, 13, 0, 0), InvoiceStatus.Issued, (2, 5, 125m));
        await AddMovementAsync(1, 2, MovementType.Out, 500, new DateTime(2026, 9, 1, 14, 0, 0));

        var result = await new StockMovementRepository(context).GetTopSellingProductsAsync(
            new DateTime(2026, 9, 1),
            new DateTime(2026, 9, 1),
            10,
            CancellationToken.None);

        Assert.Collection(
            result,
            first =>
            {
                Assert.Equal(1, first.ProductId);
                Assert.Equal(12, first.TotalSold);
                Assert.Equal(110m, first.TotalRevenue);
                Assert.Equal(2, first.MovementCount);
            },
            second =>
            {
                Assert.Equal(2, second.ProductId);
                Assert.Equal(5, second.TotalSold);
                Assert.Equal(125m, second.TotalRevenue);
            });
    }

    [Fact]
    public async Task Reports_ShouldBucketSalesByTurkeyDay()
    {
        await SeedAsync();
        // 1 Eylül 22:30 UTC = 2 Eylül 01:30 Türkiye saati.
        await AddInvoiceAsync(1, new DateTime(2026, 9, 1, 22, 30, 0), InvoiceStatus.Issued, (1, 3, 30m));
        var repository = new StockMovementRepository(context);

        var firstDay = await repository.GetTopSellingProductsAsync(
            new DateTime(2026, 9, 1), new DateTime(2026, 9, 1), 10, CancellationToken.None);
        var secondDay = await repository.GetTopSellingProductsAsync(
            new DateTime(2026, 9, 2), new DateTime(2026, 9, 2), 10, CancellationToken.None);
        var trend = await repository.GetSalesTrendsAsync(
            new DateTime(2026, 9, 1), new DateTime(2026, 9, 2), CancellationToken.None);

        Assert.Empty(firstDay);
        Assert.Equal(3, Assert.Single(secondDay).TotalSold);
        var row = Assert.Single(trend);
        Assert.Equal(new DateTime(2026, 9, 2), row.Date);
        Assert.Equal(30m, row.TotalValue);
    }

    [Fact]
    public async Task SalesTrends_ShouldReturnDailyTotalsFromMovementsAndIssuedInvoices()
    {
        await SeedAsync();
        var day1 = new DateTime(2026, 9, 1);
        await AddMovementAsync(1, 1, MovementType.In, 20, day1.AddHours(6));
        await AddInvoiceAsync(1, day1.AddHours(8), InvoiceStatus.Issued, (1, 4, 36m));
        await AddMovementAsync(2, 1, MovementType.Sale, 4, day1.AddHours(8));
        await AddInvoiceAsync(2, day1.AddHours(8.5), InvoiceStatus.Issued, (1, 1, 10m), (2, 2, 20m));
        await AddInvoiceAsync(3, day1.AddHours(8.7), InvoiceStatus.Cancelled, (1, 50, 500m));
        await AddMovementAsync(3, 2, MovementType.Out, 7, day1.AddHours(9));
        await AddMovementAsync(4, 3, MovementType.In, 9, day1.AddHours(9));
        await AddMovementAsync(5, 1, MovementType.Transfer, 5, day1.AddHours(10));
        // Türkiye'de 2 Eylül 01:30.
        await AddInvoiceAsync(4, day1.AddHours(22.5), InvoiceStatus.Issued, (2, 3, 75m));
        await AddMovementAsync(6, 2, MovementType.Sale, 3, day1.AddHours(22.5));

        interceptor.Commands.Clear();
        var trend = await new StockMovementRepository(context)
            .GetSalesTrendsAsync(day1, day1.AddDays(1), CancellationToken.None);

        // PRF-04: gün başına tek satır; iki gruplanmış sorgu.
        Assert.Equal(2, interceptor.Commands.Count);
        Assert.All(interceptor.Commands, sql => Assert.Contains("GROUP BY", sql, StringComparison.OrdinalIgnoreCase));
        Assert.Collection(
            trend,
            first =>
            {
                Assert.Equal(day1, first.Date);
                Assert.Equal((4, 29, 11), (first.TotalMovements, first.InQuantity, first.OutQuantity));
                // Manuel çıkış (7) ve iptal fatura satış değildir.
                Assert.Equal((7, 66m, 2), (first.TotalQuantity, first.TotalValue, first.InvoiceCount));
            },
            second =>
            {
                Assert.Equal(day1.AddDays(1), second.Date);
                Assert.Equal((1, 0, 3), (second.TotalMovements, second.InQuantity, second.OutQuantity));
                Assert.Equal((3, 75m, 1), (second.TotalQuantity, second.TotalValue, second.InvoiceCount));
            });
    }

    [Fact]
    public async Task Profitability_ShouldUseProductIdAsStableRevenueTieBreaker()
    {
        await SeedAsync();
        await AddInvoiceAsync(1, new DateTime(2026, 9, 1, 10, 0, 0), InvoiceStatus.Issued, (1, 4, 40m), (2, 2, 40m));

        var result = await new StockMovementRepository(context)
            .GetProfitabilityReportAsync(1, 1, CancellationToken.None);

        Assert.Equal(1, Assert.Single(result.Items).ProductId);
    }

    [Fact]
    public async Task Profitability_ShouldPreserveExistingTransaction()
    {
        await SeedAsync();
        await using var transaction = await context.Database.BeginTransactionAsync();

        await new StockMovementRepository(context)
            .GetProfitabilityReportAsync(1, 20, CancellationToken.None);

        Assert.Same(transaction, context.Database.CurrentTransaction);
        await transaction.RollbackAsync();
    }

    [Fact]
    public async Task Profitability_Cancellation_ShouldRollbackOwnedTransaction()
    {
        await SeedAsync();
        using var cancellation = new CancellationTokenSource();
        interceptor.CancelOnNextReader = cancellation;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new StockMovementRepository(context)
                .GetProfitabilityReportAsync(1, 20, cancellation.Token));

        Assert.Null(context.Database.CurrentTransaction);
    }

    public void Dispose()
    {
        context.Dispose();
        connection.Dispose();
    }

    private async Task SeedAsync()
    {
        await context.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO Categories (Id, Name, IsActive) VALUES (1, 'Kategori', 1);
            INSERT INTO Warehouses (Id, Name, IsActive) VALUES
                (1, 'Kaynak', 1), (2, 'Hedef', 1), (3, 'Pasif', 0);
            INSERT INTO Products
                (Id, Code, Name, CategoryId, UnitPrice, StockQuantity, MinStockLevel, IsActive)
            VALUES
                (1, 'P-1', 'Bir', 1, 10, 12, 5, 1),
                (2, 'P-2', 'İki', 1, 20, 1, 5, 1),
                (3, 'P-3', 'Pasif', 1, 30, 1, 5, 0);
            INSERT INTO StockLevels (Id, ProductId, WarehouseId, Quantity) VALUES
                (1, 1, 1, 6), (2, 1, 2, 6), (3, 2, 1, 1), (4, 3, 1, 1);
            """);
    }

    /// <summary>Satış faturası ekler; satırlar (ürün, miktar, KDV hariç tutar), KDV %20.</summary>
    private async Task AddInvoiceAsync(
        int id,
        DateTime issueDateUtc,
        InvoiceStatus status,
        params (int ProductId, int Quantity, decimal NetAmount)[] lines)
    {
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO Invoices (Id, Type, Status, IssueDate) VALUES ({id}, {(int)InvoiceType.Sales}, {(int)status}, {issueDateUtc})");
        var lineId = id * 100;
        foreach (var line in lines)
        {
            lineId++;
            var vat = line.NetAmount * 0.2m;
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO InvoiceItems (Id, InvoiceId, ProductId, Quantity, VatAmount, LineTotal) VALUES ({lineId}, {id}, {line.ProductId}, {line.Quantity}, {vat}, {line.NetAmount + vat})");
        }
    }

    private Task AddMovementAsync(int id, int productId, MovementType type, int quantity, DateTime dateUtc) =>
        context.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO StockMovements (Id, ProductId, WarehouseId, MovementType, Quantity, Date) VALUES ({id}, {productId}, 1, {(int)type}, {quantity}, {dateUtc})");

    private void CreateSchema()
    {
        context.Database.ExecuteSqlRaw(
            """
            CREATE TABLE Categories (Id INTEGER PRIMARY KEY, Name TEXT NOT NULL, IsActive INTEGER NOT NULL);
            CREATE TABLE Warehouses (Id INTEGER PRIMARY KEY, Name TEXT NOT NULL, IsActive INTEGER NOT NULL);
            CREATE TABLE Products (
                Id INTEGER PRIMARY KEY, Code TEXT NOT NULL, Name TEXT NOT NULL,
                CategoryId INTEGER NOT NULL, UnitPrice TEXT NOT NULL,
                StockQuantity INTEGER NOT NULL, MinStockLevel INTEGER NOT NULL,
                IsActive INTEGER NOT NULL
            );
            CREATE TABLE StockLevels (
                Id INTEGER PRIMARY KEY, ProductId INTEGER NOT NULL,
                WarehouseId INTEGER NOT NULL, Quantity INTEGER NOT NULL
            );
            CREATE TABLE StockMovements (
                Id INTEGER PRIMARY KEY, ProductId INTEGER NOT NULL,
                WarehouseId INTEGER NOT NULL, DestinationWarehouseId INTEGER NULL,
                MovementType INTEGER NOT NULL, Quantity INTEGER NOT NULL,
                QuantityDelta INTEGER NULL, Date TEXT NOT NULL
            );
            CREATE TABLE Invoices (
                Id INTEGER PRIMARY KEY, Type INTEGER NOT NULL, Status INTEGER NOT NULL,
                IssueDate TEXT NOT NULL
            );
            CREATE TABLE InvoiceItems (
                Id INTEGER PRIMARY KEY, InvoiceId INTEGER NOT NULL, ProductId INTEGER NOT NULL,
                Quantity INTEGER NOT NULL, VatAmount TEXT NOT NULL, LineTotal TEXT NOT NULL
            );
            """);
    }

    private sealed class CommandCaptureInterceptor : DbCommandInterceptor
    {
        public List<string> Commands { get; } = [];
        public CancellationTokenSource? CancelOnNextReader { get; set; }

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result)
        {
            Commands.Add(command.CommandText);
            return result;
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Commands.Add(command.CommandText);
            CancelOnNextReader?.Cancel();
            CancelOnNextReader = null;
            return ValueTask.FromResult(result);
        }
    }
}
