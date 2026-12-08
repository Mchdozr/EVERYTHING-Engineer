using EstokDemo.Core.Entities;
using EstokDemo.Core.Enums;
using EstokDemo.Infrastructure.Data;
using EstokDemo.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EstokDemo.Tests.Unit.Infrastructure.Repositories;

/// <summary>
/// Audit High #3 regression coverage: broadcast notifications (UserId == null) must track
/// read state PER USER via NotificationReads, so one user reading a broadcast does NOT clear
/// it for everyone. User-specific notifications keep their original row-level behavior.
///
/// Uses EF InMemory (mirrors ProductServiceCreateIntegrationTests). NOTE: EF InMemory does NOT
/// support ExecuteUpdateAsync; tests deliberately exercise only paths that avoid it:
///  - MarkAsReadAsync(user-specific) uses SaveChanges (supported).
///  - MarkAllAsReadAsync is exercised only with broadcasts (INSERT branch). The user-specific
///    ExecuteUpdate branch is guarded to run only when a user-specific unread row exists.
/// </summary>
public class NotificationRepositoryPerUserReadTests : IDisposable
{
    private readonly ApplicationDbContext _ctx;
    private const int UserA = 101;
    private const int UserB = 202;

    public NotificationRepositoryPerUserReadTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        _ctx = new ApplicationDbContext(options);
    }

    public void Dispose() => _ctx.Dispose();

    private NotificationRepository CreateSut() => new(_ctx);

    private async Task<Notification> SeedBroadcastAsync(string title = "Broadcast")
    {
        var n = new Notification
        {
            UserId = null, // broadcast
            Type = NotificationType.SystemNotification,
            Title = title,
            Message = "msg",
            CreatedAt = DateTime.UtcNow
        };
        _ctx.Notifications.Add(n);
        await _ctx.SaveChangesAsync();
        return n;
    }

    private async Task<Notification> SeedUserSpecificAsync(int userId, string title = "Personal")
    {
        var n = new Notification
        {
            UserId = userId,
            Type = NotificationType.SystemNotification,
            Title = title,
            Message = "msg",
            CreatedAt = DateTime.UtcNow
        };
        _ctx.Notifications.Add(n);
        await _ctx.SaveChangesAsync();
        return n;
    }

    // (a) Core High #3 regression: broadcast read by userA stays unread for userB.
    [Fact]
    public async Task MarkAsRead_Broadcast_IsolatedPerUser()
    {
        var sut = CreateSut();
        var n = await SeedBroadcastAsync();

        var marked = await sut.MarkAsReadAsync(n.Id, UserA);

        Assert.True(marked);
        Assert.Equal(0, await sut.GetUnreadCountAsync(UserA));
        Assert.Equal(1, await sut.GetUnreadCountAsync(UserB));

        // userB must still see it as unread in the dropdown listing
        var userBUnread = await sut.GetUserNotificationsAsync(UserB, take: 20, includeRead: false);
        Assert.Contains(userBUnread, x => x.Id == n.Id);

        // The shared row's IsRead must NOT have been flipped (per-user state only).
        var row = await _ctx.Notifications.AsNoTracking().FirstAsync(x => x.Id == n.Id);
        Assert.False(row.IsRead);

        // Exactly one read row exists, for userA.
        Assert.Equal(1, await _ctx.NotificationReads.CountAsync());
        Assert.True(await _ctx.NotificationReads.AnyAsync(r => r.NotificationId == n.Id && r.UserId == UserA));
    }

    // (b) MarkAllAsRead affects only the calling user.
    [Fact]
    public async Task MarkAllAsRead_Broadcast_OnlyAffectsCaller()
    {
        var sut = CreateSut();
        var n1 = await SeedBroadcastAsync("B1");
        var n2 = await SeedBroadcastAsync("B2");

        await sut.MarkAllAsReadAsync(UserA);

        Assert.Equal(0, await sut.GetUnreadCountAsync(UserA));
        Assert.Equal(2, await sut.GetUnreadCountAsync(UserB));

        // Two read rows, both for userA only.
        var reads = await _ctx.NotificationReads.ToListAsync();
        Assert.Equal(2, reads.Count);
        Assert.All(reads, r => Assert.Equal(UserA, r.UserId));
        Assert.Contains(reads, r => r.NotificationId == n1.Id);
        Assert.Contains(reads, r => r.NotificationId == n2.Id);
    }

    // (c) Idempotency: marking the same broadcast twice does not throw or duplicate.
    [Fact]
    public async Task MarkAsRead_Broadcast_IsIdempotent()
    {
        var sut = CreateSut();
        var n = await SeedBroadcastAsync();

        Assert.True(await sut.MarkAsReadAsync(n.Id, UserA));
        Assert.True(await sut.MarkAsReadAsync(n.Id, UserA)); // second call

        Assert.Equal(1, await _ctx.NotificationReads.CountAsync(r => r.NotificationId == n.Id && r.UserId == UserA));
        Assert.Equal(0, await sut.GetUnreadCountAsync(UserA));
    }

    // (d) User-specific notification preserves original row-level behavior + isolation.
    [Fact]
    public async Task MarkAsRead_UserSpecific_FlipsRowFlag_AndInvisibleToOthers()
    {
        var sut = CreateSut();
        var n = await SeedUserSpecificAsync(UserA);

        // Not visible to userB at all (ownership filter).
        Assert.Equal(0, await sut.GetUnreadCountAsync(UserB));
        var userBList = await sut.GetUserNotificationsAsync(UserB, includeRead: true);
        Assert.DoesNotContain(userBList, x => x.Id == n.Id);

        // userA marks read -> the row-level flag flips (original behavior), no NotificationReads row.
        Assert.True(await sut.MarkAsReadAsync(n.Id, UserA));
        var row = await _ctx.Notifications.AsNoTracking().FirstAsync(x => x.Id == n.Id);
        Assert.True(row.IsRead);
        Assert.NotNull(row.ReadAt);
        Assert.Equal(0, await _ctx.NotificationReads.CountAsync());
        Assert.Equal(0, await sut.GetUnreadCountAsync(UserA));
    }

    // (e) includeRead=true returns per-user IsRead in the projected entities.
    [Fact]
    public async Task GetUserNotifications_IncludeRead_ReflectsPerUserIsRead()
    {
        var sut = CreateSut();
        var n = await SeedBroadcastAsync();
        await sut.MarkAsReadAsync(n.Id, UserA);

        var forA = (await sut.GetUserNotificationsAsync(UserA, includeRead: true)).Single(x => x.Id == n.Id);
        var forB = (await sut.GetUserNotificationsAsync(UserB, includeRead: true)).Single(x => x.Id == n.Id);

        Assert.True(forA.IsRead);
        Assert.NotNull(forA.ReadAt);
        Assert.False(forB.IsRead);
        Assert.Null(forB.ReadAt);
    }

    // Ownership guard: a user cannot mark another user's user-specific notification.
    [Fact]
    public async Task MarkAsRead_OtherUsersSpecificNotification_ReturnsFalse()
    {
        var sut = CreateSut();
        var n = await SeedUserSpecificAsync(UserA);

        var marked = await sut.MarkAsReadAsync(n.Id, UserB);

        Assert.False(marked);
        var row = await _ctx.Notifications.AsNoTracking().FirstAsync(x => x.Id == n.Id);
        Assert.False(row.IsRead);
    }
}
