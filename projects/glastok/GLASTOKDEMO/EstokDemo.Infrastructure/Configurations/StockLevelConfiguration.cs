using EstokDemo.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EstokDemo.Infrastructure.Configurations;

public class StockLevelConfiguration : IEntityTypeConfiguration<StockLevel>
{
    public void Configure(EntityTypeBuilder<StockLevel> builder)
    {
        builder.ToTable("StockLevels");

        builder.HasKey(sl => sl.Id);

        builder.Property(sl => sl.Quantity)
            .HasPrecision(18, 3)
            .IsRequired();

        builder.Property(sl => sl.ReservedQuantity)
            .HasPrecision(18, 3);

        builder.HasOne(sl => sl.Product)
            .WithMany(p => p.StockLevels)
            .HasForeignKey(sl => sl.ProductId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(sl => sl.Warehouse)
            .WithMany(w => w.StockLevels)
            .HasForeignKey(sl => sl.WarehouseId)
            .OnDelete(DeleteBehavior.Restrict); // Prevent accidental deletion of stock levels

        builder.HasIndex(sl => new { sl.ProductId, sl.WarehouseId })
            .IsUnique();

        // Optimistic concurrency control
        builder.Property(sl => sl.RowVersion)
            .IsRowVersion()
            .IsConcurrencyToken();

        // Performance index for low stock queries
        builder.HasIndex(sl => sl.Quantity)
            .HasDatabaseName("IX_StockLevels_Quantity");
    }
}

