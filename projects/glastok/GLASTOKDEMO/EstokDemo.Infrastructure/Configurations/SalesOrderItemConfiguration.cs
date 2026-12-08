using EstokDemo.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EstokDemo.Infrastructure.Configurations;

public class SalesOrderItemConfiguration : IEntityTypeConfiguration<SalesOrderItem>
{
    public void Configure(EntityTypeBuilder<SalesOrderItem> builder)
    {
        builder.ToTable("SalesOrderItems");
        builder.HasKey(i => i.Id);

        builder.Property(i => i.ProductName).IsRequired().HasMaxLength(200);
        builder.Property(i => i.ProductCode).IsRequired().HasMaxLength(50);
        builder.Property(i => i.Quantity).HasPrecision(18, 3);
        // FON-18: belge anındaki birim sembolü.
        builder.Property(i => i.UnitSymbol).IsRequired().HasMaxLength(20).HasDefaultValue("adet");
        builder.Property(i => i.UnitPrice).HasColumnType("decimal(18,2)");
        builder.Property(i => i.VatRate).HasColumnType("decimal(5,2)");
        builder.Property(i => i.VatAmount).HasColumnType("decimal(18,2)");
        builder.Property(i => i.DiscountRate).HasColumnType("decimal(5,2)");
        builder.Property(i => i.DiscountAmount).HasColumnType("decimal(18,2)");
        builder.Property(i => i.LineTotal).HasColumnType("decimal(18,2)");

        builder.HasOne(i => i.SalesOrder)
            .WithMany(o => o.Items)
            .HasForeignKey(i => i.SalesOrderId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(i => i.Product)
            .WithMany()
            .HasForeignKey(i => i.ProductId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
