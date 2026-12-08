using EstokDemo.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EstokDemo.Infrastructure.Configurations;

public class SalesOrderConfiguration : IEntityTypeConfiguration<SalesOrder>
{
    public void Configure(EntityTypeBuilder<SalesOrder> builder)
    {
        builder.ToTable("SalesOrders");
        builder.HasKey(o => o.Id);

        builder.Property(o => o.OrderNumber).IsRequired().HasMaxLength(20);
        builder.Property(o => o.SubTotal).HasColumnType("decimal(18,2)");
        builder.Property(o => o.VatTotal).HasColumnType("decimal(18,2)");
        builder.Property(o => o.GrandTotal).HasColumnType("decimal(18,2)");
        builder.Property(o => o.DiscountTotal).HasColumnType("decimal(18,2)");
        builder.Property(o => o.Notes).HasMaxLength(1000);
        builder.Property(o => o.DeliveryAddress).HasMaxLength(500);
        builder.Property(o => o.FulfillmentStatus).HasDefaultValue(FulfillmentStatus.None);

        // Optimistic concurrency token — eszamanli edit'lerde son-yazan-kazanir lost-update'i
        // engellemek icin RowVersion. NOT: Bu konfigurasyonun calisabilmesi icin DB-side
        // rowversion kolonu eklenmesi (yeni migration) gerekiyor — migration deferred,
        // entity property + config eklendi ki migration applied edilince devreye girsin.
        builder.Property(o => o.RowVersion)
            .IsRowVersion()
            .IsConcurrencyToken();

        builder.HasIndex(o => o.OrderNumber).IsUnique();
        builder.HasIndex(o => new { o.Status, o.CreatedAt })
            .IsDescending(false, true)
            .HasDatabaseName("IX_SalesOrders_Status_CreatedAt");
        builder.HasIndex(o => o.CreatedAt);

        builder.HasOne(o => o.Customer)
            .WithMany(c => c.SalesOrders)
            .HasForeignKey(o => o.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(o => o.Warehouse)
            .WithMany()
            .HasForeignKey(o => o.WarehouseId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(o => o.CreatedByUser)
            .WithMany()
            .HasForeignKey(o => o.CreatedByUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
