using EstokDemo.Application.DTOs;
using EstokDemo.Application.Services;
using EstokDemo.Application.Validators;
using EstokDemo.Core.Domain.Events;
using EstokDemo.Core.Entities;
using EstokDemo.Core.Exceptions;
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
/// ÜRN-04: işletme ayarları gerçek SQL Server'da — varsayılan satır migration'la gelir; özel önek /
/// yılsız / 7 haneli numaralandırma; geçersiz ayar reddedilir; değişiklik denetim kaydına yazılır.
/// KDV, saat dilimi ve para birimi varsayılan bırakılır (süreç geneli değerler diğer testleri etkilemesin).
/// <c>ESTOK_TEST_SQLSERVER</c> verilmezse atlanır.
/// </summary>
public sealed class BusinessSettingsSqlServerTests
{
    private static string? ServerConnection => Environment.GetEnvironmentVariable("ESTOK_TEST_SQLSERVER");

    [Fact]
    public async Task CustomNumberFormat_IsUsed_InvalidSettingsRejected_ChangeAudited()
    {
        if (string.IsNullOrWhiteSpace(ServerConnection))
            return;

        var builder = new SqlConnectionStringBuilder(ServerConnection)
        {
            InitialCatalog = $"EstokSettings_{Guid.NewGuid():N}"[..40]
        };
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(builder.ConnectionString)
            .AddInterceptors(new AuditSaveChangesInterceptor(new SystemActor(), NullLogger<AuditSaveChangesInterceptor>.Instance))
            .Options;

        await using (var setup = new ApplicationDbContext(options))
        {
            await setup.Database.MigrateAsync();
        }

        try
        {
            await using (var context = new ApplicationDbContext(options))
            {
                var defaults = await context.BusinessSettings.SingleAsync();
                Assert.Equal(("FTR", "SIP", true, 5, "0;1;10;20", 180, "₺"),
                    (defaults.InvoicePrefix, defaults.OrderPrefix, defaults.NumberIncludesYear, defaults.NumberDigits,
                        defaults.VatRates, defaults.UtcOffsetMinutes, defaults.CurrencySymbol));

                var service = Service(context);
                await Assert.ThrowsAsync<ValidationException>(() => service.UpdateAsync(new BusinessSettingsDto { InvoicePrefix = "LED", OrderPrefix = "LED" }));
                await Assert.ThrowsAsync<ValidationException>(() => service.UpdateAsync(new BusinessSettingsDto { InvoicePrefix = "LED-1" }));
                await Assert.ThrowsAsync<ValidationException>(() => service.UpdateAsync(new BusinessSettingsDto { InvoicePrefix = "LEDAJANS", NumberDigits = 9 }));

                var saved = await service.UpdateAsync(new BusinessSettingsDto
                {
                    InvoicePrefix = "led",
                    OrderPrefix = "sp",
                    NumberIncludesYear = false,
                    NumberDigits = 7
                });
                Assert.Equal(("LED-0000001", "SP-0000001"), (saved.InvoiceNumberExample, saved.OrderNumberExample));
            }

            await using (var context = new ApplicationDbContext(options))
            {
                Assert.Equal("LED-0000001", await DocumentNumberGenerator.NextInvoiceNumberAsync(context));
                Assert.Equal("LED-0000002", await DocumentNumberGenerator.NextInvoiceNumberAsync(context));
                Assert.Equal("SP-0000001", await DocumentNumberGenerator.NextOrderNumberAsync(context));

                var audit = await context.AuditLogs.Where(a => a.EntityType == nameof(BusinessSettings)).ToListAsync();
                var change = Assert.Single(audit);
                Assert.Contains("InvoicePrefix", change.Details);
                Assert.Contains("NumberDigits", change.Details);
                Assert.DoesNotContain("VatRates", change.Details); // değişmeyen alan yazılmaz
            }
        }
        finally
        {
            await using var cleanup = new ApplicationDbContext(options);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }

    private static BusinessSettingsService Service(ApplicationDbContext context)
    {
        var dispatcher = new Mock<IDomainEventDispatcher>();
        dispatcher
            .Setup(d => d.DispatchAsync(It.IsAny<IDomainEvent>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        return new BusinessSettingsService(
            new BusinessSettingsRepository(context),
            new UnitOfWork(context, dispatcher.Object, NullLogger<UnitOfWork>.Instance),
            new BusinessSettingsDtoValidator());
    }

    private sealed class SystemActor : IAuditActor
    {
        public AuditActorInfo Current => AuditActorInfo.System;
    }
}
