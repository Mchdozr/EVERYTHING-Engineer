using EstokDemo.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EstokDemo.Infrastructure.Configurations;

public sealed class TelegramOutboxConfiguration : IEntityTypeConfiguration<TelegramOutbox>
{
    public void Configure(EntityTypeBuilder<TelegramOutbox> builder)
    {
        builder.ToTable("TelegramOutbox");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.ChatId).IsRequired().HasMaxLength(100);
        builder.Property(e => e.Message).IsRequired().HasMaxLength(4000);
        builder.Property(e => e.LastError).HasMaxLength(1000);
        builder.HasIndex(e => new { e.Status, e.NextRetryAt, e.CreatedAt })
            .HasDatabaseName("IX_TelegramOutbox_Status_NextRetryAt_CreatedAt");
    }
}
