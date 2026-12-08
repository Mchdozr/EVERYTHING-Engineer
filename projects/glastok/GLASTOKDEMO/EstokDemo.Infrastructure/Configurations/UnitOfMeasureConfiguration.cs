using EstokDemo.Core;
using EstokDemo.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EstokDemo.Infrastructure.Configurations;

/// <summary>FON-18: ölçü birimleri. Varsayılan birimler sabit Id'lerle eklenir (1 = Adet).</summary>
public class UnitOfMeasureConfiguration : IEntityTypeConfiguration<UnitOfMeasure>
{
    public void Configure(EntityTypeBuilder<UnitOfMeasure> builder)
    {
        builder.ToTable("Units", table => table.HasCheckConstraint(
            "CK_Units_DecimalPlaces", $"[DecimalPlaces] BETWEEN 0 AND {Quantities.MaxDecimals}"));

        builder.HasKey(u => u.Id);
        builder.Property(u => u.Code).IsRequired().HasMaxLength(20);
        builder.Property(u => u.Name).IsRequired().HasMaxLength(50);
        builder.Property(u => u.Symbol).IsRequired().HasMaxLength(20);
        builder.Property(u => u.IsActive).HasDefaultValue(true);
        builder.HasIndex(u => u.Code).IsUnique();

        builder.HasData(
            Unit(UnitOfMeasure.DefaultId, "ADET", "Adet", "adet", 0),
            Unit(2, "M", "Metre", "m", 2),
            Unit(3, "M2", "Metrekare", "m²", 2),
            Unit(4, "M3", "Metreküp", "m³", 3),
            Unit(5, "KG", "Kilogram", "kg", 3),
            Unit(6, "GR", "Gram", "gr", 0),
            Unit(7, "LT", "Litre", "lt", 3),
            Unit(8, "PAKET", "Paket", "paket", 0),
            Unit(9, "KOLI", "Koli", "koli", 0),
            Unit(10, "TAKIM", "Takım", "takım", 0),
            Unit(11, "RULO", "Rulo", "rulo", 0));
    }

    private static UnitOfMeasure Unit(int id, string code, string name, string symbol, int decimals) => new()
    {
        Id = id,
        Code = code,
        Name = name,
        Symbol = symbol,
        DecimalPlaces = decimals,
        IsActive = true
    };
}
