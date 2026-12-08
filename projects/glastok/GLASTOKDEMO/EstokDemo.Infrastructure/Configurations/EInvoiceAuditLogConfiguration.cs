using EstokDemo.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EstokDemo.Infrastructure.Configurations;

public class EInvoiceAuditLogConfiguration : IEntityTypeConfiguration<EInvoiceAuditLog>
{
    public void Configure(EntityTypeBuilder<EInvoiceAuditLog> builder)
    {
        builder.ToTable("EInvoiceAuditLogs");
        builder.HasKey(e => e.Id);

        builder.Property(e => e.Action).IsRequired().HasMaxLength(50);
        builder.Property(e => e.OldStatus).HasMaxLength(20);
        builder.Property(e => e.NewStatus).HasMaxLength(20);
        builder.Property(e => e.ErrorMessage).HasMaxLength(2000);
        builder.Property(e => e.UserId).HasMaxLength(100);
        builder.Property(e => e.IpAddress).HasMaxLength(50);

        builder.HasIndex(e => e.InvoiceId).HasDatabaseName("IX_EInvoiceAuditLogs_InvoiceId");

        builder.HasOne(e => e.Invoice)
            .WithMany()
            .HasForeignKey(e => e.InvoiceId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.Outbox)
            .WithMany()
            .HasForeignKey(e => e.OutboxId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
