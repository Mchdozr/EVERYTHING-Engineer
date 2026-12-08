using EstokDemo.Core.Entities;
using EstokDemo.Infrastructure.Data;
using EstokDemo.Infrastructure.Repositories;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EstokDemo.Tests.Unit.Infrastructure.Repositories;

/// <summary>
/// Gerçek SQL Server'a karşı (KUR-01 / EŞZ-01). <c>ESTOK_TEST_SQLSERVER</c> ortam değişkeni bir sunucu
/// bağlantı dizesi verirse (veritabanı adı olmadan) çalışır; yoksa atlanır. CI bunu SQL Server
/// servis konteyneriyle sağlar.
/// - Boş veritabanına tüm migration'lar uygulanır (temiz kurulum testi).
/// - 20 paralel istek çakışmasız, ardışık fatura numarası alır; rollback numarayı geri verir.
/// </summary>
public sealed class DocumentNumberSqlServerTests
{
    private static string? ServerConnection => Environment.GetEnvironmentVariable("ESTOK_TEST_SQLSERVER");

    [Fact]
    public async Task FreshDatabase_Migrates_AndParallelInvoiceNumbersAreUniqueAndGapless()
    {
        if (string.IsNullOrWhiteSpace(ServerConnection))
            return;

        var builder = new SqlConnectionStringBuilder(ServerConnection)
        {
            InitialCatalog = $"EstokNumberTest_{Guid.NewGuid():N}"[..40]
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
            var year = EstokDemo.Core.TurkeyTime.TodayForReports.Year; // ÜRN-04: numara yılı işletme takviminden
            await using (var seed = new ApplicationDbContext(options))
            {
                var customer = new Customer { Name = "Numara Testi" };
                seed.Customers.Add(customer);
                await seed.SaveChangesAsync();
                // Sayaç satırı yokken mevcut en büyük numaradan devam edilmeli.
                seed.Invoices.Add(new Invoice
                {
                    InvoiceNumber = $"FTR-{year}-00007",
                    CustomerId = customer.Id,
                    CreatedByUserId = await seed.Users.Select(u => u.Id).FirstAsync()
                });
                await seed.SaveChangesAsync();
            }

            var numbers = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(async () =>
            {
                await using var context = new ApplicationDbContext(options);
                await using var transaction = await context.Database.BeginTransactionAsync();
                var number = await new InvoiceRepository(context).GenerateInvoiceNumberAsync();
                await transaction.CommitAsync();
                return number;
            })));

            var expected = Enumerable.Range(8, 20).Select(n => $"FTR-{year}-{n:D5}").ToArray();
            Assert.Equal(expected, numbers.OrderBy(n => n, StringComparer.Ordinal).ToArray());

            // Rollback: numara geri alınır, sıradaki istek aynı numarayı alır (boşluk yok).
            await using (var context = new ApplicationDbContext(options))
            {
                await using var transaction = await context.Database.BeginTransactionAsync();
                Assert.Equal($"FTR-{year}-00028", await new InvoiceRepository(context).GenerateInvoiceNumberAsync());
                await transaction.RollbackAsync();
            }

            await using (var context = new ApplicationDbContext(options))
            {
                await using var transaction = await context.Database.BeginTransactionAsync();
                Assert.Equal($"FTR-{year}-00028", await new InvoiceRepository(context).GenerateInvoiceNumberAsync());
                Assert.Equal($"SIP-{year}-00001", await new SalesOrderRepository(context).GenerateOrderNumberAsync());
                await transaction.CommitAsync();
            }
        }
        finally
        {
            await using var cleanup = new ApplicationDbContext(options);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }
}
