using EstokDemo.Core.Entities;
using EstokDemo.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EstokDemo.Infrastructure.Configurations;

public class InvoiceConfiguration : IEntityTypeConfiguration<Invoice>
{
    public void Configure(EntityTypeBuilder<Invoice> builder)
    {
        builder.ToTable("Invoices");
        builder.HasKey(i => i.Id);

        builder.Property(i => i.InvoiceNumber).IsRequired().HasMaxLength(20);
        builder.Property(i => i.SubTotal).HasColumnType("decimal(18,2)");
        builder.Property(i => i.VatTotal).HasColumnType("decimal(18,2)");
        builder.Property(i => i.GrandTotal).HasColumnType("decimal(18,2)");
        builder.Property(i => i.DiscountTotal).HasColumnType("decimal(18,2)");
        builder.Property(i => i.Notes).HasMaxLength(1000);
        builder.Property(i => i.EInvoiceId).HasMaxLength(50);
        builder.Property(i => i.EInvoiceStatus).HasMaxLength(50);
        builder.Property(i => i.EInvoiceDocumentStatus).HasDefaultValue(Core.Enums.EInvoiceDocumentStatus.None);

        builder.HasIndex(i => i.InvoiceNumber).IsUnique();
        builder.HasIndex(i => i.EInvoiceDocumentStatus).HasDatabaseName("IX_Invoices_EInvoiceDocumentStatus");
        builder.HasIndex(i => new { i.Status, i.CreatedAt })
            .IsDescending(false, true)
            .HasDatabaseName("IX_Invoices_Status_CreatedAt");
        builder.HasIndex(i => i.IssueDate);

        builder.HasOne(i => i.Customer)
            .WithMany(c => c.Invoices)
            .HasForeignKey(i => i.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);

        // FON-04: bire-çok. Bire-bir ilişkide yeniden faturalama, EF'in iptal edilen faturanın
        // SalesOrderId'sini NULL'a çekmesine yol açıyordu (denetim izi kayboluyordu). "Siparişin tek
        // aktif faturası" kuralı artık iptal edilmemiş faturalara filtreli unique index ile korunur.
        builder.HasOne(i => i.SalesOrder)
            .WithMany(o => o.Invoices)
            .HasForeignKey(i => i.SalesOrderId)
            .OnDelete(DeleteBehavior.SetNull);
        builder.HasIndex(i => i.SalesOrderId)
            .IsUnique()
            .HasFilter("[SalesOrderId] IS NOT NULL AND [Status] <> 3")
            .HasDatabaseName("IX_Invoices_SalesOrderId_Active");

        builder.HasOne(i => i.Warehouse)
            .WithMany()
            .HasForeignKey(i => i.WarehouseId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(i => i.CreatedByUser)
            .WithMany()
            .HasForeignKey(i => i.CreatedByUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
