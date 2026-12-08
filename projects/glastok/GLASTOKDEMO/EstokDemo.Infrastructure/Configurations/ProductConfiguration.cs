using EstokDemo.Core.Entities;
using EstokDemo.Core.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EstokDemo.Infrastructure.Configurations;

public class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("Products");

        builder.HasKey(p => p.Id);

        // ProductCode value object conversion - Entity'den DB'ye ve DB'den Entity'ye dönüşüm
        builder.Property(p => p.Code)
            .HasConversion(
                code => code.Value,                     // Entity → Database: ProductCode'dan string'e
                value => ProductCode.Create(value))    // Database → Entity: string'den ProductCode'a (ProductCode.Create null check yapıyor)
            .IsRequired()
            .HasMaxLength(50);

        builder.Property(p => p.Name)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(p => p.Description)
            .HasMaxLength(1000);

        // Barcode value object conversion - Nullable olduğu için özel işlem
        builder.Property(p => p.Barcode)
            .HasConversion(
                barcode => barcode != null ? barcode.Value : null,  // Entity → Database
                value => value != null ? Barcode.Create(value) : null)  // Database → Entity
            .HasMaxLength(100);

        builder.Ignore(p => p.UnitPrice);
        builder.Property(p => p.UnitPriceAmount)
            .HasColumnName("UnitPrice")
            .HasColumnType("decimal(18,2)")
            .IsRequired();

        // FON-18: ondalık miktar (metre, m², kg); en fazla 3 ondalık.
        builder.Property(p => p.StockQuantity)
            .HasPrecision(18, 3)
            .IsRequired();

        builder.Property(p => p.MinStockLevel)
            .HasPrecision(18, 3)
            .IsRequired();

        builder.Property(p => p.UnitId)
            .HasDefaultValue(UnitOfMeasure.DefaultId);
        builder.HasOne(p => p.Unit)
            .WithMany()
            .HasForeignKey(p => p.UnitId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Ignore(p => p.UnitSymbol);

        builder.HasIndex(p => p.Code)
            .IsUnique();

        builder.HasIndex(p => p.Barcode)
            .IsUnique()
            .HasFilter("[Barcode] IS NOT NULL");

        builder.HasOne(p => p.Category)
            .WithMany(c => c.Products)
            .HasForeignKey(p => p.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Navigation(p => p.StockLevels)
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        // Optimistic concurrency control
        builder.Property(p => p.RowVersion)
            .IsRowVersion()
            .IsConcurrencyToken();
        // FON-15: düzenleme formunun sürümü (stok hareketleri değiştirmez).
        builder.Property(p => p.CatalogVersion)
            .IsConcurrencyToken();

        // Performance indexes for common queries
        builder.HasIndex(p => p.IsActive)
            .HasDatabaseName("IX_Products_IsActive");
        builder.HasIndex(p => p.CategoryId)
            .HasDatabaseName("IX_Products_CategoryId");
    }
}

