using EstokDemo.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EstokDemo.Infrastructure.Configurations;

/// <summary>
/// Per-user read state for broadcast notifications (Audit High #3 fix).
/// Mirrors the RefreshTokenConfiguration precedent: child table with FK to a parent
/// plus an FK to Users, and a unique key that makes mark-as-read idempotent.
/// </summary>
public class NotificationReadConfiguration : IEntityTypeConfiguration<NotificationRead>
{
    public void Configure(EntityTypeBuilder<NotificationRead> builder)
    {
        builder.ToTable("NotificationReads");

        builder.HasKey(r => r.Id);

        builder.Property(r => r.ReadAt)
            .IsRequired();

        // Deleting a notification removes its per-user read rows.
        builder.HasOne(r => r.Notification)
            .WithMany()
            .HasForeignKey(r => r.NotificationId)
            .OnDelete(DeleteBehavior.Cascade);

        // User FK is NO ACTION to avoid SQL Server "multiple cascade paths"
        // (NotificationReads -> Notifications -> Users would otherwise form a second path).
        // No User navigation needed; configure via shadow FK to a User principal.
        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(r => r.UserId)
            .OnDelete(DeleteBehavior.NoAction);

        // Unique key: a user reads a given notification at most once (idempotent upsert key).
        builder.HasIndex(r => new { r.NotificationId, r.UserId })
            .IsUnique()
            .HasDatabaseName("IX_NotificationReads_NotificationId_UserId");

        // Covering index for per-user count / mark-all queries.
        builder.HasIndex(r => r.UserId)
            .HasDatabaseName("IX_NotificationReads_UserId");
    }
}
