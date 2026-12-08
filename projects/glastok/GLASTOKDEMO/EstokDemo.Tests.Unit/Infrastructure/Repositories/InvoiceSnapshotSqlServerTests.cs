using AutoMapper;
using EstokDemo.Application.DTOs;
using EstokDemo.Application.Services;
using EstokDemo.Core.Domain.Events;
using EstokDemo.Core.Domain.ValueObjects;
using EstokDemo.Core.Entities;
using EstokDemo.Infrastructure.Auditing;
using EstokDemo.Infrastructure.Data;
using EstokDemo.Infrastructure.Repositories;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace EstokDemo.Tests.Unit.Infrastructure.Repositories;

/// <summary>
/// FON-13: kesilmiş faturanın PDF'i, kesimden sonra değişen firma profili veya müşteri kaydıyla
/// değişmez (kesim anındaki kopya); taslak fatura güncel bilgiyi gösterir. Kopya kişisel veri
/// içerdiği için denetim kaydına yazılmaz. <c>ESTOK_TEST_SQLSERVER</c> verilmezse atlanır.
/// </summary>
public sealed class InvoiceSnapshotSqlServerTests
{
    private static string? ServerConnection => Environment.GetEnvironmentVariable("ESTOK_TEST_SQLSERVER");

    [Fact]
    public async Task IssuedInvoice_KeepsPartiesFromIssueTime_DraftUsesCurrentRecords()
    {
        if (string.IsNullOrWhiteSpace(ServerConnection))
            return;

        var builder = new SqlConnectionStringBuilder(ServerConnection)
        {
            InitialCatalog = $"EstokSnapshot_{Guid.NewGuid():N}"[..40]
        };
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(builder.ConnectionString)
            .AddInterceptors(new AuditSaveChangesInterceptor(
                new SystemActor(), NullLogger<AuditSaveChangesInterceptor>.Instance))
            .Options;

        await using (var setup = new ApplicationDbContext(options))
        {
            await setup.Database.MigrateAsync();
        }

        try
        {
            int userId, customerId, warehouseId, productId;
            await using (var seed = new ApplicationDbContext(options))
            {
                userId = await seed.Users.Select(u => u.Id).FirstAsync();
                var category = new Category { Name = "Kopya" };
                var warehouse = new Warehouse { Name = "Kopya Deposu" };
                var customer = new Customer
                {
                    Name = "Eski Alıcı A.Ş.",
                    TaxNumber = "1234567890",
                    TaxOffice = "Kadıköy",
                    Address = "Eski Sokak 1",
                    City = "İstanbul"
                };
                var product = new Product
                {
                    Code = "KPY-1",
                    Name = "Kopya Ürünü",
                    Category = category,
                    UnitPrice = Money.CreateTurkishLira(10m),
                    MinStockLevel = 0
                };
                seed.CompanyProfiles.Add(new CompanyProfile
                {
                    CompanyTitle = "Eski Satıcı Ltd.",
                    TaxNumber = "9876543210",
                    TaxOffice = "Tuzla",
                    StreetName = "Sanayi Cad.",
                    City = "İstanbul"
                });
                seed.AddRange(category, warehouse, customer, product);
                await seed.SaveChangesAsync();
                product.ReceiveStock(warehouse.Id, 10);
                await seed.SaveChangesAsync();
                (customerId, warehouseId, productId) = (customer.Id, warehouse.Id, product.Id);
            }

            CreateInvoiceDto Sale() => new()
            {
                CustomerId = customerId,
                WarehouseId = warehouseId,
                Items = { new CreateInvoiceItemDto { ProductId = productId, Quantity = 1, UnitPrice = 10m } }
            };
            await RunAsync(options, service => service.CreateAndIssueInvoiceAsync(Sale(), userId));
            await RunAsync(options, service => service.CreateInvoiceAsync(Sale(), userId));

            int issuedId, draftId;
            await using (var change = new ApplicationDbContext(options))
            {
                issuedId = await change.Invoices.Where(i => i.Status == InvoiceStatus.Issued).Select(i => i.Id).SingleAsync();
                draftId = await change.Invoices.Where(i => i.Status == InvoiceStatus.Draft).Select(i => i.Id).SingleAsync();

                // Kesimden sonra firma unvanı ve müşteri adı/adresi değişir.
                var customer = await change.Customers.SingleAsync(c => c.Id == customerId);
                customer.Name = "Yeni Alıcı A.Ş.";
                customer.Address = "Yeni Cadde 2";
                var company = await change.CompanyProfiles.SingleAsync();
                company.CompanyTitle = "Yeni Satıcı Ltd.";
                await change.SaveChangesAsync();
            }

            (InvoicePartyDto? Seller, InvoicePartyDto? Buyer) issued = default, draft = default;
            await RunAsync(options, async service => issued = await service.GetPdfPartiesAsync(issuedId));
            await RunAsync(options, async service => draft = await service.GetPdfPartiesAsync(draftId));

            Assert.Equal("Eski Satıcı Ltd.", issued.Seller?.Title);
            Assert.Equal("9876543210", issued.Seller?.TaxNumber);
            Assert.Equal("Eski Alıcı A.Ş.", issued.Buyer?.Title);
            Assert.Equal("1234567890", issued.Buyer?.TaxNumber);
            Assert.Contains("Eski Sokak 1", issued.Buyer!.AddressLines);

            Assert.Equal("Yeni Satıcı Ltd.", draft.Seller?.Title);
            Assert.Equal("Yeni Alıcı A.Ş.", draft.Buyer?.Title);
            Assert.Contains("Yeni Cadde 2", draft.Buyer!.AddressLines);

            // Kesim denetim kaydında (Status) görünür; alıcının adresi ve vergi numarası kopyalanmaz.
            await using var check = new ApplicationDbContext(options);
            var invoiceAudit = await check.AuditLogs
                .Where(a => a.EntityType == nameof(Invoice) && a.EntityId == issuedId)
                .Select(a => a.Details)
                .ToListAsync();
            Assert.NotEmpty(invoiceAudit);
            Assert.All(invoiceAudit, details =>
            {
                Assert.DoesNotContain("Eski Sokak", details ?? string.Empty);
                Assert.DoesNotContain("1234567890", details ?? string.Empty);
            });
        }
        finally
        {
            await using var cleanup = new ApplicationDbContext(options);
            await cleanup.Database.EnsureDeletedAsync();
        }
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

    private sealed class SystemActor : IAuditActor
    {
        public AuditActorInfo Current => AuditActorInfo.System;
    }
}
