using EstokDemo.Core.Domain.ValueObjects;
using EstokDemo.Core.Entities;
using EstokDemo.Infrastructure.Auditing;
using EstokDemo.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EstokDemo.Tests.Unit.Infrastructure;

/// <summary>
/// GÜV-09: sipariş, fatura, stok hareketi, müşteri, firma profili ve ürün katalog değişiklikleri
/// merkezi olarak denetim kaydına yazılır.
/// </summary>
public sealed class AuditSaveChangesInterceptorTests : IDisposable
{
    private readonly ApplicationDbContext _context;

    public AuditSaveChangesInterceptorTests()
    {
        var interceptor = new AuditSaveChangesInterceptor(
            new FixedActor(new AuditActorInfo("ayse", 7, "10.0.0.1")),
            NullLogger<AuditSaveChangesInterceptor>.Instance);
        _context = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .AddInterceptors(interceptor)
            .Options);
    }

    public void Dispose() => _context.Dispose();

    [Fact]
    public async Task OrderLifecycle_IsAuditedWithActorKeyAndChangedFields()
    {
        var customer = new Customer { Name = "Müşteri A", Phone = "05000000000" };
        var order = new SalesOrder
        {
            OrderNumber = "SIP-2026-00001",
            Customer = customer,
            WarehouseId = 1,
            CreatedByUserId = 7,
            Items = { new SalesOrderItem { ProductId = 1, ProductCode = "P-1", ProductName = "Ürün", Quantity = 2, UnitPrice = 5m } }
        };
        _context.SalesOrders.Add(order);
        await _context.SaveChangesAsync();

        order.Confirm();
        await _context.SaveChangesAsync();

        var logs = await Logs("SalesOrder");
        Assert.Collection(
            logs,
            created =>
            {
                Assert.Equal(AuditActionType.Create, created.ActionType);
                Assert.Equal(order.Id, created.EntityId);
                Assert.Equal("SIP-2026-00001", created.EntityDescription);
                Assert.Equal(("ayse", (int?)7, "10.0.0.1"), (created.Username, created.UserId, created.IpAddress));
                Assert.Contains("\"Status\":\"Draft\"", created.Details);
            },
            confirmed =>
            {
                Assert.Equal(AuditActionType.Update, confirmed.ActionType);
                Assert.Equal("{\"Status\":[\"Draft\",\"Confirmed\"]}", confirmed.Details);
            });
        Assert.Single(await Logs("Customer"));
    }

    [Fact]
    public async Task CustomerChange_RecordsFieldNamesButNotPersonalData()
    {
        var customer = new Customer { Name = "Müşteri B", Phone = "05000000000" };
        _context.Customers.Add(customer);
        await _context.SaveChangesAsync();

        customer.Phone = "05999999999";
        await _context.SaveChangesAsync();

        var update = Assert.Single(await Logs("Customer"), log => log.ActionType == AuditActionType.Update);
        Assert.Equal("{\"Changed\":[\"Phone\"]}", update.Details);
        Assert.DoesNotContain("0599", update.Details);
    }

    [Fact]
    public async Task ProductPriceChange_IsAudited_StockOnlyChangeIsNot()
    {
        var product = new Product
        {
            Code = "P-9",
            Name = "Fiyatlı",
            CategoryId = 1,
            UnitPrice = Money.CreateTurkishLira(250m),
            MinStockLevel = 0
        };
        _context.Products.Add(product);
        await _context.SaveChangesAsync();

        product.ReceiveStock(1, 10);
        _context.StockMovements.Add(new StockMovement
        {
            ProductId = product.Id,
            WarehouseId = 1,
            MovementType = MovementType.In,
            Quantity = 10
        });
        await _context.SaveChangesAsync();

        product.Update("P-9", "Fiyatlı", null, null, 1, Money.CreateTurkishLira(100m), 0);
        await _context.SaveChangesAsync();

        var productLogs = await Logs("Product");
        Assert.Equal(new[] { AuditActionType.Create, AuditActionType.Update }, productLogs.Select(l => l.ActionType));
        Assert.Equal("{\"UnitPriceAmount\":[\"250\",\"100\"]}", productLogs[1].Details);
        var movement = Assert.Single(await Logs("StockMovement"));
        Assert.Equal(AuditActionType.Create, movement.ActionType);
        Assert.Contains("\"Quantity\":\"10\"", movement.Details);
    }

    [Fact]
    public async Task DraftInvoiceDeletion_KeepsDeletedId()
    {
        var invoice = new Invoice { InvoiceNumber = "FTR-2026-00001", CustomerId = 1, CreatedByUserId = 7 };
        _context.Invoices.Add(invoice);
        await _context.SaveChangesAsync();
        var invoiceId = invoice.Id;

        _context.Invoices.Remove(invoice);
        await _context.SaveChangesAsync();

        var deleted = Assert.Single(await Logs("Invoice"), log => log.ActionType == AuditActionType.Delete);
        Assert.Equal(invoiceId, deleted.EntityId);
        Assert.Equal("FTR-2026-00001", deleted.EntityDescription);
    }

    [Fact]
    public async Task UnauditedEntities_DoNotProduceLogs()
    {
        _context.Categories.Add(new Category { Name = "Kategori" });
        await _context.SaveChangesAsync();

        Assert.Empty(await _context.AuditLogs.ToListAsync());
    }

    private Task<List<AuditLog>> Logs(string entityType) =>
        _context.AuditLogs.Where(log => log.EntityType == entityType).OrderBy(log => log.Id).ToListAsync();

    private sealed class FixedActor(AuditActorInfo actor) : IAuditActor
    {
        public AuditActorInfo Current => actor;
    }
}
