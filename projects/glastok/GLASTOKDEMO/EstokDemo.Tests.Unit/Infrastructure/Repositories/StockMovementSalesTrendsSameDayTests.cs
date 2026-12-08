using EstokDemo.Core.Entities;
using EstokDemo.Infrastructure.Data;
using EstokDemo.Infrastructure.Repositories;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EstokDemo.Tests.Unit.Infrastructure.Repositories;

/// <summary>
/// Batch 6 fix#9 — aynı gün (startDate == endDate) satış trendi raporu alınabilmeli.
/// Repository gün aralığını [gün 00:00, ertesi gün 00:00) Türkiye saatiyle kapsar (FON-11).
/// </summary>
public class StockMovementSalesTrendsSameDayTests : IDisposable
{
    private readonly ApplicationDbContext _ctx;
    private readonly SqliteConnection _connection;

    public StockMovementSalesTrendsSameDayTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(_connection)
            .AddInterceptors(new SqliteDecimalSumInterceptor())
            .Options;
        _ctx = new ApplicationDbContext(options);
        _ctx.Database.ExecuteSqlRaw(
            """
            CREATE TABLE Products (
                Id INTEGER PRIMARY KEY,
                Code TEXT NOT NULL,
                Name TEXT NOT NULL,
                UnitPrice TEXT NOT NULL,
                IsActive INTEGER NOT NULL
            );
            CREATE TABLE StockMovements (
                Id INTEGER PRIMARY KEY,
                ProductId INTEGER NOT NULL,
                WarehouseId INTEGER NOT NULL,
                MovementType INTEGER NOT NULL,
                Quantity INTEGER NOT NULL,
                Date TEXT NOT NULL
            );
            CREATE TABLE Invoices (
                Id INTEGER PRIMARY KEY,
                Type INTEGER NOT NULL,
                Status INTEGER NOT NULL,
                IssueDate TEXT NOT NULL
            );
            CREATE TABLE InvoiceItems (
                Id INTEGER PRIMARY KEY,
                InvoiceId INTEGER NOT NULL,
                ProductId INTEGER NOT NULL,
                Quantity INTEGER NOT NULL,
                VatAmount TEXT NOT NULL,
                LineTotal TEXT NOT NULL
            );
            """);
    }

    public void Dispose()
    {
        _ctx.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task GetSalesTrendsAsync_SameDayRange_ReturnsThatDaySale()
    {
        // Arrange — belirli bir günün ortasında kesilmiş fatura ve stok düşümü.
        var issuedAt = new DateTime(2026, 6, 4, 13, 30, 0, DateTimeKind.Utc);

        await _ctx.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO Products (Id, Code, Name, UnitPrice, IsActive) VALUES (1, 'SKU-1', 'Trend Ürünü', 50, 1)");
        await _ctx.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO Invoices (Id, Type, Status, IssueDate) VALUES (1, {(int)InvoiceType.Sales}, {(int)InvoiceStatus.Issued}, {issuedAt})");
        await _ctx.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO InvoiceItems (Id, InvoiceId, ProductId, Quantity, VatAmount, LineTotal) VALUES (1, 1, 1, 3, {30m}, {180m})");
        await _ctx.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO StockMovements (Id, ProductId, WarehouseId, MovementType, Quantity, Date) VALUES (1, 1, 1, {(int)MovementType.Sale}, 3, {issuedAt})");

        var repo = new StockMovementRepository(_ctx);

        // Act — startDate == endDate (aynı gün, saat 00:00).
        var sameDay = issuedAt.Date;
        var trends = await repo.GetSalesTrendsAsync(sameDay, sameDay);

        // Assert — aynı-gün aralığı o günün satışını içermeli (boş olmamalı).
        var row = Assert.Single(trends);
        Assert.Equal(sameDay, row.Date);
        Assert.Equal(3, row.TotalQuantity);
        Assert.Equal(150m, row.TotalValue);
        Assert.Equal(1, row.InvoiceCount);
    }
}
