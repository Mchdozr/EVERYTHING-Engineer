using System.Text.Json;
using System.Data.Common;
using EstokDemo.Application.DTOs;
using EstokDemo.Application.Services;
using EstokDemo.Core.Entities;
using EstokDemo.Infrastructure.Data;
using EstokDemo.Infrastructure.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace EstokDemo.Tests.Unit.Application.Services;

public sealed class DashboardServiceTests : IDisposable
{
    private readonly SqliteConnection connection;
    private readonly ApplicationDbContext context;
    private readonly CountingCommandInterceptor commandInterceptor = new();

    public DashboardServiceTests()
    {
        connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(connection)
            .AddInterceptors(commandInterceptor)
            .Options;
        context = new ApplicationDbContext(options);
        CreateDashboardSchema();
    }

    [Fact]
    public async Task GetSummaryAsync_ShouldProjectCountsLowStockAndRecentMovements()
    {
        var now = DateTime.UtcNow;
        await SeedAsync(now);
        var service = new DashboardService(context);

        var result = await service.GetSummaryAsync(DashboardPermissions.All, CancellationToken.None);

        Assert.Equal(2, result.ProductCount);
        Assert.Equal(2, result.WarehouseCount);
        Assert.Equal(1, result.CategoryCount);
        Assert.NotNull(result.LowStock);
        Assert.Equal(1, result.LowStock.TotalCount);
        Assert.Single(result.LowStock.Items);
        Assert.Equal("LOW-1", result.LowStock.Items[0].ProductCode);
        Assert.Equal(3, result.RecentMovements!.Count);
    }

    [Fact]
    public async Task GetSummaryAsync_ShouldUseAtMostFiveSqlQueries()
    {
        await SeedAsync(DateTime.UtcNow);
        commandInterceptor.Reset();

        await new DashboardService(context)
            .GetSummaryAsync(DashboardPermissions.All, CancellationToken.None);

        Assert.Equal(5, commandInterceptor.Count);
    }

    [Fact]
    public async Task GetSummaryAsync_ShouldUseActiveWarehouseFallback_WhenOnlyStockLevelIsInactive()
    {
        await SeedLowStockWarehouseScenarioAsync(includeActiveStockLevel: false);
        var service = new DashboardService(context);

        var result = await service.GetSummaryAsync(DashboardPermissions.All, CancellationToken.None);

        Assert.NotNull(result.LowStock);
        Assert.Equal(1, result.LowStock.TotalCount);
        var item = Assert.Single(result.LowStock.Items);
        Assert.Equal("LOW-PASSIVE", item.ProductCode);
        Assert.Equal(1, item.WarehouseId);
    }

    [Fact]
    public async Task GetSummaryAsync_ShouldNotDuplicateProduct_WhenActiveAndInactiveStockLevelsExist()
    {
        await SeedLowStockWarehouseScenarioAsync(includeActiveStockLevel: true);
        var service = new DashboardService(context);

        var result = await service.GetSummaryAsync(DashboardPermissions.All, CancellationToken.None);

        Assert.NotNull(result.LowStock);
        Assert.Equal(1, result.LowStock.TotalCount);
        var item = Assert.Single(result.LowStock.Items);
        Assert.Equal("LOW-PASSIVE", item.ProductCode);
        Assert.Equal(1, item.WarehouseId);
    }

    [Fact]
    public async Task GetSummaryAsync_ShouldAggregateTransferAsSourceOutAndDestinationIn()
    {
        var now = DateTime.UtcNow;
        await SeedAsync(now);
        var service = new DashboardService(context);

        var result = await service.GetSummaryAsync(DashboardPermissions.All, CancellationToken.None);

        var source = Assert.Single(result.WarehouseMovements!, item => item.WarehouseName == "Kaynak");
        Assert.Equal(4, source.Inbound);
        Assert.Equal(7, source.Outbound);
        var destination = Assert.Single(result.WarehouseMovements!, item => item.WarehouseName == "Hedef");
        Assert.Equal(7, destination.Inbound);
        Assert.Equal(2, destination.Outbound);
    }

    [Fact]
    public async Task GetSummaryAsync_ShouldNotExposeOrQueryUnauthorizedSections()
    {
        await SeedAsync(DateTime.UtcNow);
        commandInterceptor.Reset();
        var service = new DashboardService(context);
        var permissions = new DashboardPermissions(
            CanViewProducts: false,
            CanViewWarehouses: true,
            CanViewCategories: false,
            CanViewReports: false,
            CanViewStockMovements: false);

        var result = await service.GetSummaryAsync(permissions, CancellationToken.None);

        Assert.Null(result.ProductCount);
        Assert.Equal(2, result.WarehouseCount);
        Assert.Null(result.CategoryCount);
        Assert.Null(result.LowStock);
        Assert.Null(result.RecentMovements);
        Assert.Null(result.WarehouseMovements);
        Assert.Single(commandInterceptor.Commands);
        Assert.Contains("Warehouses", commandInterceptor.Commands[0]);
        Assert.DoesNotContain("Products", commandInterceptor.Commands[0]);
        Assert.DoesNotContain("Categories", commandInterceptor.Commands[0]);
        Assert.DoesNotContain("StockLevels", commandInterceptor.Commands[0]);
        Assert.DoesNotContain("StockMovements", commandInterceptor.Commands[0]);
    }

    [Fact]
    public async Task GetSummaryAsync_ShouldExcludeInactiveProductFromLowStock()
    {
        await context.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO Categories (Id, Name, IsActive) VALUES (1, 'Kategori', 1);
            INSERT INTO Warehouses (Id, Name, IsActive) VALUES (1, 'Aktif', 1);
            INSERT INTO Products (Id, Code, Name, CategoryId, StockQuantity, MinStockLevel, IsActive)
            VALUES (1, 'PASSIVE', 'Pasif Ürün', 1, 1, 5, 0);
            INSERT INTO StockLevels (Id, ProductId, WarehouseId, Quantity) VALUES (1, 1, 1, 1);
            """);

        var result = await new DashboardService(context)
            .GetSummaryAsync(DashboardPermissions.All, CancellationToken.None);

        Assert.NotNull(result.LowStock);
        Assert.Equal(0, result.LowStock.TotalCount);
        Assert.Empty(result.LowStock.Items);
    }

    [Fact]
    public async Task GetSummaryAsync_LowStock_UsesSingleThresholdDefinition()
    {
        // FON-12: minimum 0 "eşik yok"; miktar minimuma eşitse düşük değil, altındaysa düşük.
        await context.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO Categories (Id, Name, IsActive) VALUES (1, 'Kategori', 1);
            INSERT INTO Warehouses (Id, Name, IsActive) VALUES (1, 'Aktif', 1);
            INSERT INTO Products (Id, Code, Name, CategoryId, StockQuantity, MinStockLevel, IsActive) VALUES
              (1, 'NO-MIN', 'Eşiksiz', 1, 0, 0, 1),
              (2, 'AT-MIN', 'Eşikte', 1, 5, 5, 1),
              (3, 'BELOW', 'Altında', 1, 4, 5, 1);
            INSERT INTO StockLevels (Id, ProductId, WarehouseId, Quantity) VALUES (1, 1, 1, 0), (2, 2, 1, 5), (3, 3, 1, 4);
            """);

        var result = await new DashboardService(context)
            .GetSummaryAsync(DashboardPermissions.All, CancellationToken.None);

        Assert.Equal(1, result.LowStock!.TotalCount);
        Assert.Equal("BELOW", Assert.Single(result.LowStock.Items).ProductCode);
    }

    [Fact]
    public async Task GetSummaryAsync_ShouldReturnNullWarehouse_WhenNoActiveWarehouseExists()
    {
        await context.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO Categories (Id, Name, IsActive) VALUES (1, 'Kategori', 1);
            INSERT INTO Warehouses (Id, Name, IsActive) VALUES (2, 'Pasif', 0);
            INSERT INTO Products (Id, Code, Name, CategoryId, StockQuantity, MinStockLevel, IsActive)
            VALUES (1, 'NO-WH', 'Deposuz Ürün', 1, 0, 5, 1);
            """);

        var result = await new DashboardService(context)
            .GetSummaryAsync(DashboardPermissions.All, CancellationToken.None);

        var item = Assert.Single(result.LowStock!.Items);
        Assert.Null(item.WarehouseId);
    }

    [Fact]
    public async Task GetSummaryAsync_ShouldUseSignedAdjustmentAndIgnoreLegacyNullDirection()
    {
        await context.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO Categories (Id, Name, IsActive) VALUES (1, 'Kategori', 1);
            INSERT INTO Warehouses (Id, Name, IsActive) VALUES (1, 'Depo', 1);
            INSERT INTO Products (Id, Code, Name, CategoryId, StockQuantity, MinStockLevel, IsActive)
            VALUES (1, 'P-1', 'Ürün', 1, 10, 1, 1);
            INSERT INTO StockMovements
                (Id, ProductId, WarehouseId, DestinationWarehouseId, MovementType, Quantity, QuantityDelta, Date)
            VALUES
                (1, 1, 1, NULL, 4, 5, 5, '2026-09-01T10:00:00Z'),
                (2, 1, 1, NULL, 4, 3, -3, '2026-09-01T09:00:00Z'),
                (3, 1, 1, NULL, 4, 7, NULL, '2026-09-01T08:00:00Z');
            """);
        var permissions = new DashboardPermissions(false, false, false, false, true);

        var result = await new DashboardService(context)
            .GetSummaryAsync(permissions, CancellationToken.None);

        var warehouse = Assert.Single(result.WarehouseMovements!);
        Assert.Equal(5, warehouse.Inbound);
        Assert.Equal(3, warehouse.Outbound);
    }

    [Fact]
    public void DashboardPayload_ShouldContainOnlyDashboardFields()
    {
        var payload = new DashboardSummaryDto
        {
            RecentMovements =
            [
                new DashboardStockMovementDto
                {
                    Id = 1,
                    ProductName = "Ürün",
                    WarehouseName = "Depo",
                    MovementType = MovementType.In,
                    Quantity = 2,
                    Date = DateTime.UtcNow
                }
            ]
        };

        var json = JsonSerializer.Serialize(payload);

        Assert.DoesNotContain("unitPrice", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("barcode", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("notes", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("userId", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ipAddress", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("destinationWarehouse", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DashboardPayload_ShouldBeSmallerThanEquivalentLegacyResponses()
    {
        var movementDate = new DateTime(2026, 9, 1, 10, 0, 0, DateTimeKind.Utc);
        var summary = new DashboardSummaryDto
        {
            ProductCount = 1,
            WarehouseCount = 1,
            CategoryCount = 1,
            LowStock = new DashboardLowStockDto
            {
                TotalCount = 1,
                Items =
                [
                    new DashboardLowStockItemDto
                    {
                        ProductId = 1,
                        ProductCode = "LOW-1",
                        ProductName = "Az Ürün",
                        CategoryName = "Kategori",
                        WarehouseId = 1,
                        CurrentStock = 2,
                        MinStockLevel = 5
                    }
                ]
            },
            RecentMovements =
            [
                new DashboardStockMovementDto
                {
                    Id = 1,
                    ProductName = "Az Ürün",
                    WarehouseName = "Depo",
                    MovementType = MovementType.In,
                    Quantity = 2,
                    Date = movementDate
                }
            ],
            WarehouseMovements =
            [
                new DashboardWarehouseMovementDto
                {
                    WarehouseId = 1,
                    WarehouseName = "Depo",
                    Inbound = 2,
                    Outbound = 0
                }
            ]
        };
        var legacyResponses = new object[]
        {
            new
            {
                Items = new[]
                {
                    new
                    {
                        Id = 1, Code = "LOW-1", Name = "Az Ürün", Description = "Açıklama",
                        Barcode = "8690000000001", CategoryId = 1, CategoryName = "Kategori",
                        UnitPrice = 10m, StockQuantity = 2, MinStockLevel = 5, IsActive = true
                    }
                },
                TotalCount = 1, PageNumber = 1, PageSize = 1
            },
            new
            {
                Items = new[]
                {
                    new
                    {
                        ProductId = 1, ProductCode = "LOW-1", ProductName = "Az Ürün",
                        CategoryName = "Kategori", WarehouseId = 1, WarehouseName = "Depo",
                        CurrentStock = 2, MinStockLevel = 5, Deficit = 3
                    }
                },
                TotalCount = 1, PageNumber = 1, PageSize = 200
            },
            new[] { new { Id = 1, Name = "Depo", Code = "D1", Address = "Adres", IsActive = true } },
            new[] { new { Id = 1, Name = "Kategori", Description = "Açıklama", IsActive = true } },
            new
            {
                Items = new[]
                {
                    new
                    {
                        Id = 1, ProductId = 1, ProductName = "Az Ürün", WarehouseId = 1,
                        WarehouseName = "Depo", DestinationWarehouseId = (int?)null,
                        DestinationWarehouseName = (string?)null, MovementType = MovementType.In,
                        Quantity = 2, Date = movementDate, UserId = (int?)1,
                        UserName = "tester", Notes = "not"
                    }
                },
                TotalCount = 1, PageNumber = 1, PageSize = 50
            }
        };

        var summaryBytes = JsonSerializer.SerializeToUtf8Bytes(summary).Length;
        var legacyBytes = legacyResponses.Sum(response =>
            JsonSerializer.SerializeToUtf8Bytes(response).Length);

        Assert.True(summaryBytes < legacyBytes, $"Summary: {summaryBytes}, legacy total: {legacyBytes}");
    }

    public void Dispose()
    {
        context.Dispose();
        connection.Dispose();
    }

    private async Task SeedAsync(DateTime now)
    {
        await context.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO Categories (Id, Name, IsActive) VALUES (1, 'Kategori', 1);
            INSERT INTO Warehouses (Id, Name, IsActive) VALUES (1, 'Kaynak', 1), (2, 'Hedef', 1);
            INSERT INTO Products (Id, Code, Name, CategoryId, StockQuantity, MinStockLevel, IsActive)
            VALUES (1, 'LOW-1', 'Az Ürün', 1, 2, 5, 1), (2, 'OK-1', 'Normal Ürün', 1, 20, 5, 1);
            INSERT INTO StockLevels (Id, ProductId, WarehouseId, Quantity) VALUES (1, 1, 1, 2);
            """);
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO StockMovements
                (Id, ProductId, WarehouseId, DestinationWarehouseId, MovementType, Quantity, Date)
            VALUES
                (1, 1, 1, 2, {(int)MovementType.Transfer}, 7, {now.AddDays(-1)}),
                (2, 2, 1, NULL, {(int)MovementType.In}, 4, {now.AddDays(-2)}),
                (3, 2, 2, NULL, {(int)MovementType.Out}, 2, {now.AddDays(-3)});
            """);
    }

    private async Task SeedLowStockWarehouseScenarioAsync(bool includeActiveStockLevel)
    {
        await context.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO Categories (Id, Name, IsActive) VALUES (1, 'Kategori', 1);
            INSERT INTO Warehouses (Id, Name, IsActive)
            VALUES (1, 'Aktif Depo', 1), (2, 'Pasif Depo', 0);
            INSERT INTO Products (Id, Code, Name, CategoryId, StockQuantity, MinStockLevel, IsActive)
            VALUES (1, 'LOW-PASSIVE', 'Pasif Depolu Ürün', 1, 2, 5, 1);
            INSERT INTO StockLevels (Id, ProductId, WarehouseId, Quantity)
            VALUES (1, 1, 2, 2);
            """);

        if (includeActiveStockLevel)
        {
            await context.Database.ExecuteSqlRawAsync(
                """
                INSERT INTO StockLevels (Id, ProductId, WarehouseId, Quantity)
                VALUES (2, 1, 1, 2);
                """);
        }
    }

    private void CreateDashboardSchema()
    {
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            CREATE TABLE Categories (Id INTEGER PRIMARY KEY, Name TEXT NOT NULL, IsActive INTEGER NOT NULL);
            CREATE TABLE Warehouses (Id INTEGER PRIMARY KEY, Name TEXT NOT NULL, IsActive INTEGER NOT NULL);
            CREATE TABLE Products (
                Id INTEGER PRIMARY KEY,
                Code TEXT NOT NULL,
                Name TEXT NOT NULL,
                CategoryId INTEGER NOT NULL,
                StockQuantity INTEGER NOT NULL,
                MinStockLevel INTEGER NOT NULL,
                IsActive INTEGER NOT NULL);
            CREATE TABLE StockLevels (
                Id INTEGER PRIMARY KEY,
                ProductId INTEGER NOT NULL,
                WarehouseId INTEGER NOT NULL,
                Quantity INTEGER NOT NULL);
            CREATE TABLE StockMovements (
                Id INTEGER PRIMARY KEY,
                ProductId INTEGER NOT NULL,
                WarehouseId INTEGER NOT NULL,
                DestinationWarehouseId INTEGER NULL,
                MovementType INTEGER NOT NULL,
                Quantity INTEGER NOT NULL,
                QuantityDelta INTEGER NULL,
                Date TEXT NOT NULL);
            """;
        command.ExecuteNonQuery();
    }

    private sealed class CountingCommandInterceptor : DbCommandInterceptor
    {
        public List<string> Commands { get; } = [];
        public int Count => Commands.Count;

        public void Reset() => Commands.Clear();

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Commands.Add(command.CommandText);
            return ValueTask.FromResult(result);
        }
    }
}
