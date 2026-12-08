using System.Data.Common;
using EstokDemo.Core.Entities;
using EstokDemo.Core.Enums;
using EstokDemo.Infrastructure.Data;
using EstokDemo.Infrastructure.Repositories;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace EstokDemo.Tests.Unit.Infrastructure.Repositories;

public sealed class NotificationQueryShapeTests : IDisposable
{
    private readonly SqliteConnection connection = new("Data Source=:memory:");
    private readonly CommandCaptureInterceptor interceptor = new();
    private readonly ApplicationDbContext context;

    public NotificationQueryShapeTests()
    {
        connection.Open();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(connection)
            .AddInterceptors(interceptor)
            .Options;
        context = new ApplicationDbContext(options);
        context.Database.ExecuteSqlRaw(
            """
            CREATE TABLE Notifications (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                UserId INTEGER NULL,
                Type INTEGER NOT NULL,
                Title TEXT NOT NULL,
                Message TEXT NOT NULL,
                IsRead INTEGER NOT NULL,
                CreatedAt TEXT NOT NULL,
                ReadAt TEXT NULL,
                EntityType TEXT NULL,
                EntityId INTEGER NULL,
                NavigationUrl TEXT NULL
            );
            CREATE TABLE NotificationReads (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                NotificationId INTEGER NOT NULL,
                UserId INTEGER NOT NULL,
                ReadAt TEXT NOT NULL
            );
            """);
    }

    [Fact]
    public async Task GetUserNotifications_FiltersOrdersAndTakes_InSingleSqlQuery()
    {
        var now = DateTime.UtcNow;
        context.Notifications.AddRange(
            Enumerable.Range(1, 30).Select(i => new Notification
            {
                Type = NotificationType.SystemNotification,
                Title = $"Broadcast {i}",
                Message = "message",
                CreatedAt = now.AddMinutes(-i)
            }));
        context.Notifications.Add(new Notification
        {
            UserId = 7,
            Type = NotificationType.SystemNotification,
            Title = "Personal",
            Message = "message",
            CreatedAt = now.AddSeconds(1)
        });
        context.Notifications.Add(new Notification
        {
            UserId = 8,
            Type = NotificationType.SystemNotification,
            Title = "Other user",
            Message = "message",
            CreatedAt = now.AddSeconds(2)
        });
        await context.SaveChangesAsync();

        var firstBroadcastId = await context.Notifications
            .Where(n => n.UserId == null)
            .Select(n => n.Id)
            .FirstAsync();
        context.NotificationReads.Add(new NotificationRead
        {
            NotificationId = firstBroadcastId,
            UserId = 7,
            ReadAt = now
        });
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();
        interceptor.Clear();

        var result = (await new NotificationRepository(context)
            .GetUserNotificationsAsync(7, take: 5, includeRead: false))
            .ToList();

        Assert.Equal(5, result.Count);
        Assert.DoesNotContain(result, n => n.UserId == 8 || n.IsRead);
        Assert.Equal("Personal", result[0].Title);
        var command = Assert.Single(interceptor.Commands);
        Assert.Contains("LIMIT", command, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("LEFT JOIN", command, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, CountOccurrences(command, "NotificationReads"));
    }

    private static int CountOccurrences(string value, string search)
    {
        var count = 0;
        var offset = 0;
        while ((offset = value.IndexOf(search, offset, StringComparison.Ordinal)) >= 0)
        {
            count++;
            offset += search.Length;
        }

        return count;
    }

    public void Dispose()
    {
        context.Dispose();
        connection.Dispose();
    }

    private sealed class CommandCaptureInterceptor : DbCommandInterceptor
    {
        public List<string> Commands { get; } = [];

        public void Clear() => Commands.Clear();

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result)
        {
            Commands.Add(command.CommandText);
            return result;
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Commands.Add(command.CommandText);
            return ValueTask.FromResult(result);
        }
    }
}
