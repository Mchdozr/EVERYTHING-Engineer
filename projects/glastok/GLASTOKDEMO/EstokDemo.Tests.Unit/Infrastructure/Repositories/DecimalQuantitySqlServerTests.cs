using AutoMapper;
using EstokDemo.Application.DTOs;
using EstokDemo.Application.Services;
using EstokDemo.Core.Domain.Events;
using EstokDemo.Core.Domain.Services;
using EstokDemo.Core.Domain.ValueObjects;
using EstokDemo.Core.Entities;
using EstokDemo.Core.Exceptions;
using EstokDemo.Infrastructure.Data;
using EstokDemo.Infrastructure.Repositories;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace EstokDemo.Tests.Unit.Infrastructure.Repositories;

/// <summary>
/// FON-18: gerçek SQL Server'da metreyle stok girişi ve Hızlı Satış; miktarlar decimal(18,3) olarak
/// kayıpsız saklanır, belge satırı birimi taşır, birimin hassasiyetini aşan miktar reddedilir ve stok
/// değişmez. <c>ESTOK_TEST_SQLSERVER</c> verilmezse atlanır.
/// </summary>
public sealed class DecimalQuantitySqlServerTests
{
    private const int MetreUnitId = 2; // migration tohumu

    private static string? ServerConnection => Environment.GetEnvironmentVariable("ESTOK_TEST_SQLSERVER");

    [Fact]
    public async Task MetreProduct_ReceiveAndQuickSale_KeepFractionsAndUnit()
    {
        if (string.IsNullOrWhiteSpace(ServerConnection))
            return;

        var builder = new SqlConnectionStringBuilder(ServerConnection)
        {
            InitialCatalog = $"EstokDecimal_{Guid.NewGuid():N}"[..40]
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
            int userId, warehouseId, customerId, metreId, adetId;
            await using (var seed = new ApplicationDbContext(options))
            {
                userId = await seed.Users.Select(u => u.Id).FirstAsync();
                Assert.Equal("m", (await seed.Units.SingleAsync(u => u.Id == MetreUnitId)).Symbol);
                var category = new Category { Name = "Ondalık" };
                var warehouse = new Warehouse { Name = "Ondalık Deposu" };
                var customer = new Customer { Name = "Ondalık Müşterisi" };
                var metre = new Product
                {
                    Code = "SRT-M",
                    Name = "Şerit LED",
                    Category = category,
                    UnitPrice = Money.CreateTurkishLira(12.40m),
                    UnitId = MetreUnitId
                };
                var adet = new Product
                {
                    Code = "PNL-A",
                    Name = "Panel",
                    Category = category,
                    UnitPrice = Money.CreateTurkishLira(100m)
                };
                seed.AddRange(category, warehouse, customer, metre, adet);
                await seed.SaveChangesAsync();
                (warehouseId, customerId, metreId, adetId) = (warehouse.Id, customer.Id, metre.Id, adet.Id);
            }

            var receipt = await InventoryAsync(options, s => s.ReceiveStockAsync(metreId, warehouseId, 12.5m, userId, null));
            Assert.True(receipt.Success, receipt.ErrorMessage);
            Assert.True((await InventoryAsync(options, s => s.ReceiveStockAsync(adetId, warehouseId, 10m, userId, null))).Success);

            await InvoiceServiceAsync(options, s => s.CreateAndIssueInvoiceAsync(new CreateInvoiceDto
            {
                CustomerId = customerId,
                WarehouseId = warehouseId,
                Items = { new CreateInvoiceItemDto { ProductId = metreId, Quantity = 2.25m, UnitPrice = 12.40m } }
            }, userId));

            // Hassasiyet ihlalleri: metre 3 ondalık, adet küsurat → reddedilir, stok değişmez.
            var tooPrecise = await InventoryAsync(options, s => s.IssueStockAsync(metreId, warehouseId, 0.005m, userId, null));
            Assert.False(tooPrecise.Success);
            Assert.Contains("ondalık", tooPrecise.ErrorMessage);
            await Assert.ThrowsAsync<ValidationException>(() => InvoiceServiceAsync(options, s => s.CreateAndIssueInvoiceAsync(new CreateInvoiceDto
            {
                CustomerId = customerId,
                WarehouseId = warehouseId,
                Items = { new CreateInvoiceItemDto { ProductId = adetId, Quantity = 1.5m, UnitPrice = 100m } }
            }, userId)));

            await using var check = new ApplicationDbContext(options);
            Assert.Equal(10.25m, await check.StockLevels.Where(l => l.ProductId == metreId).Select(l => l.Quantity).SingleAsync());
            Assert.Equal(10.25m, await check.Products.Where(p => p.Id == metreId).Select(p => p.StockQuantity).SingleAsync());
            Assert.Equal(10m, await check.Products.Where(p => p.Id == adetId).Select(p => p.StockQuantity).SingleAsync());
            var line = await check.InvoiceItems.SingleAsync();
            Assert.Equal((2.25m, "m", 33.48m), (line.Quantity, line.UnitSymbol, line.LineTotal)); // 27,90 + %20
            Assert.Equal(2.25m, await check.StockMovements
                .Where(m => m.ProductId == metreId && m.MovementType == MovementType.Sale)
                .Select(m => m.Quantity).SingleAsync());
        }
        finally
        {
            await using var cleanup = new ApplicationDbContext(options);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }

    private static async Task<StockMovementResult> InventoryAsync(
        DbContextOptions<ApplicationDbContext> options,
        Func<InventoryService, Task<StockMovementResult>> operation)
    {
        await using var context = new ApplicationDbContext(options);
        return await operation(new InventoryService(
            new ProductRepository(context),
            new StockMovementRepository(context),
            new WarehouseRepository(context),
            UnitOfWork(context)));
    }

    private static async Task InvoiceServiceAsync(DbContextOptions<ApplicationDbContext> options, Func<InvoiceService, Task> action)
    {
        await using var context = new ApplicationDbContext(options);
        await action(new InvoiceService(
            new InvoiceRepository(context),
            new SalesOrderRepository(context),
            new CustomerRepository(context),
            new ProductRepository(context),
            new StockMovementRepository(context),
            UnitOfWork(context),
            Mock.Of<IMapper>(),
            new IdempotencyRepository(context),
            new CompanyProfileRepository(context)));
    }

    private static UnitOfWork UnitOfWork(ApplicationDbContext context)
    {
        var dispatcher = new Mock<IDomainEventDispatcher>();
        dispatcher
            .Setup(d => d.DispatchAsync(It.IsAny<IDomainEvent>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        return new UnitOfWork(context, dispatcher.Object, NullLogger<UnitOfWork>.Instance);
    }
}
