using EstokDemo.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EstokDemo.Infrastructure.Configurations;

public class EInvoiceOutboxConfiguration : IEntityTypeConfiguration<EInvoiceOutbox>
{
    public void Configure(EntityTypeBuilder<EInvoiceOutbox> builder)
    {
        builder.ToTable("EInvoiceOutbox");
        builder.HasKey(e => e.Id);

        builder.Property(e => e.InvoiceNumber).IsRequired().HasMaxLength(16);
        builder.Property(e => e.DocumentType).IsRequired().HasMaxLength(20);
        builder.Property(e => e.UblXmlPath).HasMaxLength(500);
        builder.Property(e => e.SignedXmlPath).HasMaxLength(500);
        builder.Property(e => e.PdfPath).HasMaxLength(500);
        builder.Property(e => e.EnvelopeId).HasMaxLength(100);
        builder.Property(e => e.GibResponseCode).HasMaxLength(10);
        builder.Property(e => e.GibResponseMessage).HasMaxLength(2000);
        builder.Property(e => e.LastError).HasMaxLength(2000);
        builder.Property(e => e.CreatedByUserId).HasMaxLength(100);

        builder.HasIndex(e => new { e.Status, e.NextRetryAt, e.CreatedAt })
            .HasDatabaseName("IX_EInvoiceOutbox_Status_NextRetryAt_CreatedAt");
        builder.HasIndex(e => e.InvoiceUuid).IsUnique().HasDatabaseName("IX_EInvoiceOutbox_InvoiceUuid");
        builder.HasIndex(e => e.InvoiceId).HasDatabaseName("IX_EInvoiceOutbox_InvoiceId");

        builder.HasOne(e => e.Invoice)
            .WithMany()
            .HasForeignKey(e => e.InvoiceId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
