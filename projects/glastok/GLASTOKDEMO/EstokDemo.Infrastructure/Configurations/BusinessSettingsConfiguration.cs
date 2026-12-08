using EstokDemo.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EstokDemo.Infrastructure.Configurations;

/// <summary>ÜRN-04: işletme ayarları — tek satır (Id = 1), varsayılanlar önceki sabit davranış.</summary>
public class BusinessSettingsConfiguration : IEntityTypeConfiguration<BusinessSettings>
{
    public void Configure(EntityTypeBuilder<BusinessSettings> builder)
    {
        builder.ToTable("BusinessSettings", table =>
        {
            table.HasCheckConstraint("CK_BusinessSettings_Singleton", "[Id] = 1");
            table.HasCheckConstraint("CK_BusinessSettings_NumberDigits", "[NumberDigits] BETWEEN 3 AND 9");
            table.HasCheckConstraint("CK_BusinessSettings_UtcOffset", "[UtcOffsetMinutes] BETWEEN -720 AND 840");
        });

        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.InvoicePrefix).IsRequired().HasMaxLength(8).IsUnicode(false);
        builder.Property(s => s.OrderPrefix).IsRequired().HasMaxLength(8).IsUnicode(false);
        builder.Property(s => s.VatRates).IsRequired().HasMaxLength(100).IsUnicode(false);
        builder.Property(s => s.DefaultVatRate).HasPrecision(5, 2);
        builder.Property(s => s.CurrencyCode).IsRequired().HasMaxLength(3).IsUnicode(false);
        builder.Property(s => s.CurrencySymbol).IsRequired().HasMaxLength(5);

        builder.HasData(new BusinessSettings());
    }
}
