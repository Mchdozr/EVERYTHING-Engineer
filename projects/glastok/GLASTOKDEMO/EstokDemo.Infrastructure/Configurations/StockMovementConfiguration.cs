using EstokDemo.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EstokDemo.Infrastructure.Configurations;

public class StockMovementConfiguration : IEntityTypeConfiguration<StockMovement>
{
    public void Configure(EntityTypeBuilder<StockMovement> builder)
    {
        builder.ToTable("StockMovements");

        builder.HasKey(sm => sm.Id);

        builder.Property(sm => sm.Quantity)
            .HasPrecision(18, 3)
            .IsRequired();

        builder.Property(sm => sm.QuantityDelta)
            .HasPrecision(18, 3)
            .IsRequired(false);

        builder.Property(sm => sm.MovementType)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(sm => sm.Notes)
            .HasMaxLength(1000);

        builder.HasOne(sm => sm.Product)
            .WithMany(p => p.StockMovements)
            .HasForeignKey(sm => sm.ProductId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(sm => sm.Warehouse)
            .WithMany(w => w.StockMovements)
            .HasForeignKey(sm => sm.WarehouseId)
            .OnDelete(DeleteBehavior.Restrict);

        // Hedef depo ilişkisi (sadece Transfer işlemlerinde kullanılır)
        builder.HasOne(sm => sm.DestinationWarehouse)
            .WithMany() // Warehouse'da DestinationStockMovements collection'ı yok
            .HasForeignKey(sm => sm.DestinationWarehouseId)
            .OnDelete(DeleteBehavior.Restrict) // Depo silindiğinde hareket kaydı korunur
            .IsRequired(false); // Nullable - sadece Transfer'de gerekli

        builder.HasOne(sm => sm.User)
            .WithMany(u => u.StockMovements)
            .HasForeignKey(sm => sm.UserId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(sm => new { sm.ProductId, sm.WarehouseId, sm.Date });

        // Hedef depo için ek index (Transfer sorgularında performans için)
        builder.HasIndex(sm => sm.DestinationWarehouseId);

        // Performance indexes for common queries
        builder.HasIndex(sm => new { sm.MovementType, sm.Date })
            .IsDescending(false, true)
            .IncludeProperties(sm => new
            {
                sm.ProductId,
                sm.WarehouseId,
                sm.Quantity
            })
            .HasDatabaseName("IX_StockMovements_MovementType_Date");
        builder.HasIndex(sm => sm.Date)
            .HasDatabaseName("IX_StockMovements_Date");
    }
}

