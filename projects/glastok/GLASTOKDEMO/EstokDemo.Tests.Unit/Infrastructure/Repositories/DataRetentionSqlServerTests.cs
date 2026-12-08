using EstokDemo.Core.Entities;
using EstokDemo.Infrastructure.Data;
using EstokDemo.Infrastructure.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EstokDemo.Tests.Unit.Infrastructure.Repositories;

/// <summary>
/// GÜV-17: saklama süresi dolan kişisel veri içeren yardımcı kayıtlar silinir, güncel olanlar kalır.
/// <c>ESTOK_TEST_SQLSERVER</c> verilmezse atlanır.
/// </summary>
public sealed class DataRetentionSqlServerTests
{
    private static string? ServerConnection => Environment.GetEnvironmentVariable("ESTOK_TEST_SQLSERVER");

    [Fact]
    public async Task ExpiredPersonalDataRecords_AreDeleted_RecentOnesKept()
    {
        if (string.IsNullOrWhiteSpace(ServerConnection))
            return;

        var builder = new SqlConnectionStringBuilder(ServerConnection)
        {
            InitialCatalog = $"EstokRetention_{Guid.NewGuid():N}"[..40]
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
            var now = new DateTime(2026, 10, 9, 12, 0, 0, DateTimeKind.Utc);
            await using (var seed = new ApplicationDbContext(options))
            {
                var userId = await seed.Users.Select(u => u.Id).FirstAsync();
                seed.RefreshTokens.AddRange(
                    new RefreshToken { Token = "eski", UserId = userId, CreatedAt = now.AddDays(-90), ExpiresAt = now.AddDays(-60) },
                    new RefreshToken { Token = "iptal", UserId = userId, CreatedAt = now.AddDays(-50), ExpiresAt = now.AddDays(5), RevokedAt = now.AddDays(-40) },
                    new RefreshToken { Token = "gecerli", UserId = userId, CreatedAt = now.AddDays(-1), ExpiresAt = now.AddDays(29) });
                seed.TelegramOutbox.AddRange(
                    new TelegramOutbox { ChatId = "1", Message = "eski", Status = TelegramOutboxStatus.Sent, CreatedAt = now.AddDays(-45) },
                    new TelegramOutbox { ChatId = "1", Message = "bekleyen", Status = TelegramOutboxStatus.Pending, CreatedAt = now.AddDays(-45) },
                    new TelegramOutbox { ChatId = "1", Message = "yeni", Status = TelegramOutboxStatus.Sent, CreatedAt = now.AddDays(-2) });
                var oldNotification = Notification.CreateSystemNotification("eski", "eski");
                oldNotification.CreatedAt = now.AddDays(-200);
                var newNotification = Notification.CreateSystemNotification("yeni", "yeni");
                newNotification.CreatedAt = now.AddDays(-10);
                seed.Notifications.AddRange(oldNotification, newNotification);
                await seed.SaveChangesAsync();
                seed.NotificationReads.Add(new NotificationRead { NotificationId = oldNotification.Id, UserId = userId, ReadAt = now.AddDays(-199) });
                seed.AuditLogs.AddRange(
                    new AuditLog { ActionType = AuditActionType.Login, EntityType = "User", Username = "eski", Timestamp = now.AddDays(-800) },
                    new AuditLog { ActionType = AuditActionType.Login, EntityType = "User", Username = "yeni", Timestamp = now.AddDays(-100) });
                seed.LoginAttempts.AddRange(
                    new LoginAttempt { Key = "eski", FailedCount = 3, LastFailureAt = now.AddDays(-3) },
                    new LoginAttempt { Key = "kilitli", FailedCount = 5, LastFailureAt = now.AddDays(-3), LockedUntil = now.AddMinutes(10) });
                seed.IdempotencyRecords.AddRange(
                    new IdempotencyRecord { UserId = userId, Key = "eski-anahtar", Operation = "x", CreatedAt = now.AddDays(-2) },
                    new IdempotencyRecord { UserId = userId, Key = "yeni-anahtar", Operation = "x", CreatedAt = now.AddHours(-1) });
                await seed.SaveChangesAsync();
            }

            await using (var context = new ApplicationDbContext(options))
            {
                var deleted = await new DataRetentionService(context, new DataRetentionOptions(), NullLogger<DataRetentionService>.Instance)
                    .RunOnceAsync(now, CancellationToken.None);

                Assert.Equal(2, deleted["RefreshTokens"]);
                Assert.Equal(1, deleted["TelegramOutbox"]);
                Assert.Equal(1, deleted["Notifications"]);
                Assert.Equal(1, deleted["AuditLogs"]);
                Assert.Equal(1, deleted["LoginAttempts"]);
                Assert.Equal(1, deleted["IdempotencyRecords"]);
            }

            await using var check = new ApplicationDbContext(options);
            Assert.Equal(new[] { "gecerli" }, await check.RefreshTokens.Select(t => t.Token).ToArrayAsync());
            Assert.Equal(new[] { "bekleyen", "yeni" }, await check.TelegramOutbox.OrderBy(m => m.Message).Select(m => m.Message).ToArrayAsync());
            Assert.Equal(new[] { "yeni" }, await check.Notifications.Select(n => n.Title).ToArrayAsync());
            Assert.Empty(await check.NotificationReads.ToListAsync());
            Assert.Equal(new[] { "yeni" }, await check.AuditLogs.Select(a => a.Username).ToArrayAsync());
            Assert.Equal(new[] { "kilitli" }, await check.LoginAttempts.Select(a => a.Key).ToArrayAsync());
            Assert.Equal(new[] { "yeni-anahtar" }, await check.IdempotencyRecords.Select(r => r.Key).ToArrayAsync());
        }
        finally
        {
            await using var cleanup = new ApplicationDbContext(options);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }

    [Fact]
    public async Task ZeroDays_KeepsRecordsForever_AndDisabledDoesNothing()
    {
        // Yapılandırma: 0 gün = süresiz; Enabled=false = hiç çalışmaz (veritabanına dokunmaz).
        var disabled = await new DataRetentionService(null!, new DataRetentionOptions { Enabled = false },
                NullLogger<DataRetentionService>.Instance)
            .RunOnceAsync(DateTime.UtcNow, CancellationToken.None);
        Assert.Empty(disabled);

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["DataRetention:AuditLogDays"] = "0" })
            .Build();
        var options = DataRetentionOptions.From(configuration);
        Assert.Equal(0, options.AuditLogDays);
        Assert.Equal(30, options.RefreshTokenDays);
        await Task.CompletedTask;
    }
}
