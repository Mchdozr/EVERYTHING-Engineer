using AutoMapper;
using EstokDemo.Application.DTOs;
using EstokDemo.Application.Services;
using EstokDemo.Core.Domain.Events;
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
/// FON-04: iptal edilen faturanın yerine yenisi kesilince eski faturanın sipariş bağlantısı
/// kayboluyordu (bire-bir ilişki). Artık iki fatura da siparişe bağlı kalır; siparişin aynı anda
/// yalnızca bir aktif faturası olabilir. <c>ESTOK_TEST_SQLSERVER</c> verilmezse atlanır.
/// </summary>
public sealed class InvoiceReissueSqlServerTests
{
    private static string? ServerConnection => Environment.GetEnvironmentVariable("ESTOK_TEST_SQLSERVER");

    [Fact]
    public async Task ReinvoicedOrder_KeepsCancelledInvoiceLink_AndAllowsOneActiveInvoice()
    {
        if (string.IsNullOrWhiteSpace(ServerConnection))
            return;

        var builder = new SqlConnectionStringBuilder(ServerConnection)
        {
            InitialCatalog = $"EstokReissue_{Guid.NewGuid():N}"[..40]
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
            int orderId, userId, customerId;
            await using (var seed = new ApplicationDbContext(options))
            {
                userId = await seed.Users.Select(u => u.Id).FirstAsync();
                var category = new Category { Name = "Fatura" };
                var warehouse = new Warehouse { Name = "Fatura Deposu" };
                var customer = new Customer { Name = "Fatura Müşterisi" };
                var product = new Product
                {
                    Code = "FTR-1",
                    Name = "Faturalı Ürün",
                    Category = category,
                    UnitPrice = Money.CreateTurkishLira(10m),
                    MinStockLevel = 0
                };
                seed.AddRange(category, warehouse, customer, product);
                await seed.SaveChangesAsync();
                customerId = customer.Id;

                product.ReceiveStock(warehouse.Id, 10);
                product.ReserveStock(warehouse.Id, 3);
                var order = new SalesOrder
                {
                    OrderNumber = "SIP-2026-00010",
                    CustomerId = customer.Id,
                    WarehouseId = warehouse.Id,
                    CreatedByUserId = userId,
                    Status = OrderStatus.Confirmed,
                    Items =
                    {
                        new SalesOrderItem
                        {
                            ProductId = product.Id,
                            ProductCode = "FTR-1",
                            ProductName = "Faturalı Ürün",
                            Quantity = 3,
                            UnitPrice = 10m
                        }
                    }
                };
                seed.SalesOrders.Add(order);
                await seed.SaveChangesAsync();
                orderId = order.Id;
            }

            // Kes → iptal et → yeniden kes.
            var first = await CreateFromOrderAsync(options, orderId, userId);
            await RunAsync(options, service => service.IssueInvoiceAsync(first));
            await RunAsync(options, service => service.CancelInvoiceAsync(first));
            var second = await CreateFromOrderAsync(options, orderId, userId);
            await RunAsync(options, service => service.IssueInvoiceAsync(second));

            await using (var check = new ApplicationDbContext(options))
            {
                var invoices = await check.Invoices
                    .Where(i => i.Id == first || i.Id == second)
                    .OrderBy(i => i.Id)
                    .Select(i => new { i.Id, i.SalesOrderId, i.Status })
                    .ToListAsync();
                Assert.Equal(
                    new[] { (first, (int?)orderId, InvoiceStatus.Cancelled), (second, (int?)orderId, InvoiceStatus.Issued) },
                    invoices.Select(i => (i.Id, i.SalesOrderId, i.Status)).ToArray());
            }

            // Aktif fatura varken ikinci fatura: servis reddeder, veritabanı da (filtreli unique index).
            await Assert.ThrowsAsync<InvalidOperationException>(() => CreateFromOrderAsync(options, orderId, userId));
            await using (var direct = new ApplicationDbContext(options))
            {
                direct.Invoices.Add(new Invoice
                {
                    InvoiceNumber = "MANUEL-00001",
                    CustomerId = customerId,
                    SalesOrderId = orderId,
                    CreatedByUserId = userId
                });
                await Assert.ThrowsAsync<DbUpdateException>(() => direct.SaveChangesAsync());
            }
        }
        finally
        {
            await using var cleanup = new ApplicationDbContext(options);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }

    private static async Task<int> CreateFromOrderAsync(
        DbContextOptions<ApplicationDbContext> options,
        int orderId,
        int userId)
    {
        await RunAsync(options, service => service.CreateInvoiceFromOrderAsync(
            new CreateInvoiceFromOrderDto { SalesOrderId = orderId }, userId));
        await using var context = new ApplicationDbContext(options);
        return await context.Invoices.Where(i => i.SalesOrderId == orderId).MaxAsync(i => i.Id);
    }

    private static async Task RunAsync(DbContextOptions<ApplicationDbContext> options, Func<InvoiceService, Task> action)
    {
        await using var context = new ApplicationDbContext(options);
        var dispatcher = new Mock<IDomainEventDispatcher>();
        dispatcher
            .Setup(d => d.DispatchAsync(It.IsAny<IDomainEvent>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        await action(new InvoiceService(
            new InvoiceRepository(context),
            new SalesOrderRepository(context),
            new CustomerRepository(context),
            new ProductRepository(context),
            new StockMovementRepository(context),
            new UnitOfWork(context, dispatcher.Object, NullLogger<UnitOfWork>.Instance),
            Mock.Of<IMapper>(),
            new IdempotencyRepository(context),
            new CompanyProfileRepository(context)));
    }
}
