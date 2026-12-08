using System.Text.Json;
using EstokDemo.Core.Entities;
using EstokDemo.Core.Exceptions;
using EstokDemo.Infrastructure.Auditing;
using EstokDemo.Infrastructure.Data;
using EstokDemo.Infrastructure.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EstokDemo.Tests.Unit.Infrastructure.Repositories;

/// <summary>
/// GÜV-17: KVKK md. 11 dışa aktarma ve silme (anonimleştirme). <c>ESTOK_TEST_SQLSERVER</c> verilmezse atlanır.
/// </summary>
public sealed class CustomerPrivacySqlServerTests
{
    private static string? ServerConnection => Environment.GetEnvironmentVariable("ESTOK_TEST_SQLSERVER");

    [Fact]
    public async Task ExportAndAnonymize_FollowKvkkAndTaxRetentionRules()
    {
        if (string.IsNullOrWhiteSpace(ServerConnection))
            return;

        var builder = new SqlConnectionStringBuilder(ServerConnection)
        {
            InitialCatalog = $"EstokPrivacy_{Guid.NewGuid():N}"[..40]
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
            int privateId, invoicedId;
            await using (var seed = new ApplicationDbContext(options))
            {
                var userId = await seed.Users.Select(u => u.Id).FirstAsync();
                var privateCustomer = new Customer
                {
                    Name = "Ayşe Yılmaz",
                    Phone = "05321234567",
                    Email = "ayse@example.com",
                    Address = "Çiçek Sok. 5",
                    TaxNumber = "12345678901"
                };
                var invoicedCustomer = new Customer { Name = "Faturalı Müşteri", Phone = "05329876543" };
                seed.Customers.AddRange(privateCustomer, invoicedCustomer);
                await seed.SaveChangesAsync();
                (privateId, invoicedId) = (privateCustomer.Id, invoicedCustomer.Id);

                seed.SalesOrders.Add(new SalesOrder
                {
                    OrderNumber = "SIP-2026-00099",
                    CustomerId = privateId,
                    CreatedByUserId = userId,
                    DeliveryAddress = "Çiçek Sok. 5 Kadıköy",
                    Notes = "Kapıcıya bırakın"
                });
                seed.Invoices.AddRange(
                    new Invoice { InvoiceNumber = "TASLAK-1", CustomerId = privateId, CreatedByUserId = userId },
                    // FON-13: iptal edilmiş faturada kesim anındaki alıcı kopyası durur.
                    new Invoice
                    {
                        InvoiceNumber = "IPTAL-1",
                        CustomerId = privateId,
                        CreatedByUserId = userId,
                        Status = InvoiceStatus.Cancelled,
                        BuyerSnapshotJson = "{\"Title\":\"Ayşe Yılmaz\",\"AddressLines\":[\"Eski Adres 7\"],\"Phone\":\"05321234567\"}"
                    },
                    new Invoice { InvoiceNumber = "KESIK-1", CustomerId = invoicedId, CreatedByUserId = userId, Status = InvoiceStatus.Issued });
                seed.Notifications.Add(Notification.CreateSystemNotification("Yeni sipariş", "Müşteri: Ayşe Yılmaz, SIP-2026-00099"));
                seed.AuditLogs.Add(new AuditLog
                {
                    ActionType = AuditActionType.Create,
                    EntityType = nameof(Customer),
                    EntityId = privateId,
                    EntityDescription = "Ayşe Yılmaz",
                    Username = "admin"
                });
                await seed.SaveChangesAsync();
            }

            // Dışa aktarma: kayıt, sipariş/teslimat adresi, fatura ve değişiklik geçmişi; işlem kaydedilir.
            await using (var context = new ApplicationDbContext(options))
            {
                var export = await NewService(context).ExportAsync(privateId, CancellationToken.None);
                var json = JsonSerializer.Serialize(export);
                Assert.Contains("05321234567", json);
                Assert.Contains("SIP-2026-00099", json);
                Assert.Contains("TASLAK-1", json);
                Assert.Contains("FaturadakiAliciBilgisi", json);
                Assert.Contains("Eski Adres 7", json); // yalnızca faturadaki kopyada var
                Assert.Contains("KayitDegisiklikleri", json);
                Assert.True(await context.AuditLogs.AnyAsync(a =>
                    a.ActionType == AuditActionType.Export && a.EntityId == privateId && a.Username == "yetkili"));
            }

            // Kesilmiş faturası olan müşteri: vergi mevzuatı gereği anonimleştirilemez, veri değişmez.
            await using (var context = new ApplicationDbContext(options))
            {
                await Assert.ThrowsAsync<ValidationException>(
                    () => NewService(context).AnonymizeAsync(invoicedId, CancellationToken.None));
            }

            await using (var context = new ApplicationDbContext(options))
            {
                await NewService(context).AnonymizeAsync(privateId, CancellationToken.None);
            }

            await using var check = new ApplicationDbContext(options);
            var customer = await check.Customers.SingleAsync(c => c.Id == privateId);
            Assert.Equal($"Anonim Müşteri #{privateId}", customer.Name);
            Assert.Null(customer.Phone);
            Assert.Null(customer.Email);
            Assert.Null(customer.Address);
            Assert.Null(customer.TaxNumber);
            Assert.False(customer.IsActive);
            var order = await check.SalesOrders.SingleAsync(o => o.CustomerId == privateId);
            Assert.Null(order.DeliveryAddress);
            Assert.Null(order.Notes);
            Assert.DoesNotContain("Ayşe", (await check.Notifications.SingleAsync()).Message);
            Assert.Null((await check.Invoices.SingleAsync(i => i.InvoiceNumber == "IPTAL-1")).BuyerSnapshotJson);
            Assert.DoesNotContain(await check.AuditLogs.Where(a => a.EntityId == privateId).Select(a => a.EntityDescription).ToListAsync(),
                description => description != null && description.Contains("Ayşe"));
            Assert.Equal("Faturalı Müşteri", (await check.Customers.SingleAsync(c => c.Id == invoicedId)).Name);
        }
        finally
        {
            await using var cleanup = new ApplicationDbContext(options);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }

    private static CustomerPrivacyService NewService(ApplicationDbContext context) =>
        new(context, new FixedActor());

    private sealed class FixedActor : IAuditActor
    {
        public AuditActorInfo Current { get; } = new("yetkili", 1, "10.0.0.5");
    }
}
