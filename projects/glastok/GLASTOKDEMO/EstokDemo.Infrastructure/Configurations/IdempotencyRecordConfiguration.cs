using EstokDemo.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EstokDemo.Infrastructure.Configurations;

public sealed class IdempotencyRecordConfiguration : IEntityTypeConfiguration<IdempotencyRecord>
{
    public void Configure(EntityTypeBuilder<IdempotencyRecord> builder)
    {
        builder.ToTable("IdempotencyRecords");
        builder.HasKey(e => new { e.UserId, e.Key });
        builder.Property(e => e.Key).HasMaxLength(100);
        builder.Property(e => e.Operation).IsRequired().HasMaxLength(50);
        builder.HasIndex(e => e.CreatedAt).HasDatabaseName("IX_IdempotencyRecords_CreatedAt");
    }
}
