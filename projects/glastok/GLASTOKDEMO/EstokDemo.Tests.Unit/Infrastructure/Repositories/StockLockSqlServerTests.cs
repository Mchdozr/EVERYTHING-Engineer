using AutoMapper;
using EstokDemo.Application.DTOs;
using EstokDemo.Application.Services;
using EstokDemo.Core.Domain.Events;
using EstokDemo.Core.Domain.Services;
using EstokDemo.Core.Domain.ValueObjects;
using EstokDemo.Core.Entities;
using EstokDemo.Infrastructure.Data;
using EstokDemo.Infrastructure.Repositories;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace EstokDemo.Tests.Unit.Infrastructure.Repositories;

/// <summary>
/// EŞZ-04: aynı ürüne yoğun eşzamanlı yazma. Önceden 20 paralel girişin 8'i "eşzamanlı güncelleme
/// hatası" ile reddediliyordu (RowVersion çakışması, 3 deneme). Ürün satırı işlem başında kilitlenince
/// işlemler sıraya girer, hepsi başarılı olur ve stok tutarlı kalır. <c>ESTOK_TEST_SQLSERVER</c>
/// verilmezse atlanır.
/// </summary>
public sealed class StockLockSqlServerTests
{
    private const int Parallel = 20;

    private static string? ServerConnection => Environment.GetEnvironmentVariable("ESTOK_TEST_SQLSERVER");

    [Fact]
    public async Task ParallelStockOperationsOnSameProduct_AllSucceedAndStayConsistent()
    {
        if (string.IsNullOrWhiteSpace(ServerConnection))
            return;

        var builder = new SqlConnectionStringBuilder(ServerConnection)
        {
            InitialCatalog = $"EstokStockLock_{Guid.NewGuid():N}"[..40]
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
            int productId, warehouseId, customerId, userId;
            await using (var seed = new ApplicationDbContext(options))
            {
                userId = await seed.Users.Select(u => u.Id).FirstAsync();
                var category = new Category { Name = "Kilit" };
                var warehouse = new Warehouse { Name = "Kilit Deposu" };
                var customer = new Customer { Name = "Kilit Müşterisi" };
                var product = new Product
                {
                    Code = "STK-1",
                    Name = "Yoğun Ürün",
                    Category = category,
                    UnitPrice = Money.CreateTurkishLira(10m),
                    MinStockLevel = 0
                };
                seed.AddRange(category, warehouse, customer, product);
                await seed.SaveChangesAsync();
                (productId, warehouseId, customerId) = (product.Id, warehouse.Id, customer.Id);
            }

            // 20 paralel giriş (5'er adet)
            var receipts = await RunParallelAsync(options, service =>
                service.ReceiveStockAsync(productId, warehouseId, 5, userId, null));
            Assert.All(receipts, result => Assert.True(result.Success, result.ErrorMessage));
            Assert.Equal(100, await StockAsync(options, productId, warehouseId));

            // 20 paralel çıkış (2'şer adet) ve aynı anda 20 paralel hızlı satış (1'er adet)
            var issues = RunParallelAsync(options, service =>
                service.IssueStockAsync(productId, warehouseId, 2, userId, null));
            var sales = Task.WhenAll(Enumerable.Range(0, Parallel).Select(_ => Task.Run(async () =>
            {
                await using var context = new ApplicationDbContext(options);
                await CreateInvoiceService(context).CreateAndIssueInvoiceAsync(new CreateInvoiceDto
                {
                    CustomerId = customerId,
                    WarehouseId = warehouseId,
                    Items = { new CreateInvoiceItemDto { ProductId = productId, Quantity = 1, UnitPrice = 10m } }
                }, userId);
            })));
            await sales;
            Assert.All(await issues, result => Assert.True(result.Success, result.ErrorMessage));

            Assert.Equal(100 - Parallel * 2 - Parallel, await StockAsync(options, productId, warehouseId));
            await using var check = new ApplicationDbContext(options);
            Assert.Equal(40, await check.Products.Where(p => p.Id == productId).Select(p => p.StockQuantity).SingleAsync());
            Assert.Equal(Parallel, await check.Invoices.CountAsync(i => i.Status == InvoiceStatus.Issued));
        }
        finally
        {
            await using var cleanup = new ApplicationDbContext(options);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }

    private static Task<StockMovementResult[]> RunParallelAsync(
        DbContextOptions<ApplicationDbContext> options,
        Func<InventoryService, Task<StockMovementResult>> operation) =>
        Task.WhenAll(Enumerable.Range(0, Parallel).Select(_ => Task.Run(async () =>
        {
            await using var context = new ApplicationDbContext(options);
            var service = new InventoryService(
                new ProductRepository(context),
                new StockMovementRepository(context),
                new WarehouseRepository(context),
                CreateUnitOfWork(context));
            return await operation(service);
        })));

    private static async Task<decimal> StockAsync(DbContextOptions<ApplicationDbContext> options, int productId, int warehouseId)
    {
        await using var context = new ApplicationDbContext(options);
        return await context.StockLevels
            .Where(level => level.ProductId == productId && level.WarehouseId == warehouseId)
            .Select(level => level.Quantity)
            .SingleAsync();
    }

    private static InvoiceService CreateInvoiceService(ApplicationDbContext context) => new(
        new InvoiceRepository(context),
        new SalesOrderRepository(context),
        new CustomerRepository(context),
        new ProductRepository(context),
        new StockMovementRepository(context),
        CreateUnitOfWork(context),
        Mock.Of<IMapper>(),
        new IdempotencyRepository(context),
        new CompanyProfileRepository(context));

    private static UnitOfWork CreateUnitOfWork(ApplicationDbContext context)
    {
        var dispatcher = new Mock<IDomainEventDispatcher>();
        dispatcher
            .Setup(d => d.DispatchAsync(It.IsAny<IDomainEvent>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        return new UnitOfWork(context, dispatcher.Object, NullLogger<UnitOfWork>.Instance);
    }
}
