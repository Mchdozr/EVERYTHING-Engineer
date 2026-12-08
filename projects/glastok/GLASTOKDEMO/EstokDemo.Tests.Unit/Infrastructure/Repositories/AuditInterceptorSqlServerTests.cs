using EstokDemo.Core.Entities;
using EstokDemo.Infrastructure.Auditing;
using EstokDemo.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EstokDemo.Tests.Unit.Infrastructure.Repositories;

/// <summary>
/// GÜV-09: denetim kaydı iş işlemiyle aynı transaction'da yazılır; işlem geri alınırsa denetim kaydı
/// da geri alınır, onaylanırsa kalır. <c>ESTOK_TEST_SQLSERVER</c> verilmezse atlanır.
/// </summary>
public sealed class AuditInterceptorSqlServerTests
{
    private static string? ServerConnection => Environment.GetEnvironmentVariable("ESTOK_TEST_SQLSERVER");

    [Fact]
    public async Task AuditLogsFollowTheBusinessTransaction()
    {
        if (string.IsNullOrWhiteSpace(ServerConnection))
            return;

        var builder = new SqlConnectionStringBuilder(ServerConnection)
        {
            InitialCatalog = $"EstokAudit_{Guid.NewGuid():N}"[..40]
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
            await using (var rolledBack = new ApplicationDbContext(options))
            {
                await using var transaction = await rolledBack.Database.BeginTransactionAsync();
                rolledBack.Customers.Add(new Customer { Name = "Geri Alınan" });
                await rolledBack.SaveChangesAsync();
                await transaction.RollbackAsync();
            }

            await using (var committed = new ApplicationDbContext(options))
            {
                await using var transaction = await committed.Database.BeginTransactionAsync();
                committed.Customers.Add(new Customer { Name = "Kaydedilen" });
                await committed.SaveChangesAsync();
                await transaction.CommitAsync();
            }

            await using var check = new ApplicationDbContext(options);
            var log = Assert.Single(await check.AuditLogs.ToListAsync());
            Assert.Equal(("Customer", AuditActionType.Create, "Kaydedilen", "system"),
                (log.EntityType, log.ActionType, log.EntityDescription, log.Username));
            Assert.Equal(await check.Customers.Select(c => c.Id).SingleAsync(), log.EntityId);
        }
        finally
        {
            await using var cleanup = new ApplicationDbContext(options);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }

    private sealed class SystemActor : IAuditActor
    {
        public AuditActorInfo Current => AuditActorInfo.System;
    }
}
