using EstokDemo.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EstokDemo.Infrastructure.Configurations;

public class CompanyProfileConfiguration : IEntityTypeConfiguration<CompanyProfile>
{
    public void Configure(EntityTypeBuilder<CompanyProfile> builder)
    {
        builder.ToTable("CompanyProfiles");
        builder.HasKey(c => c.Id);

        builder.Property(c => c.TaxNumber).IsRequired().HasMaxLength(11);
        builder.Property(c => c.CompanyTitle).IsRequired().HasMaxLength(300);
        builder.Property(c => c.TaxOffice).IsRequired().HasMaxLength(100);
        builder.Property(c => c.StreetName).HasMaxLength(200);
        builder.Property(c => c.BuildingNumber).HasMaxLength(20);
        builder.Property(c => c.CitySubdivision).HasMaxLength(100);
        builder.Property(c => c.City).IsRequired().HasMaxLength(100);
        builder.Property(c => c.PostalZone).HasMaxLength(10);
        builder.Property(c => c.Country).IsRequired().HasMaxLength(50);

        builder.Property(c => c.EInvoiceIntegrator).IsRequired().HasMaxLength(50);
        builder.Property(c => c.SenderAlias).HasMaxLength(100);
        builder.Property(c => c.EncryptedUsername).HasMaxLength(500);
        builder.Property(c => c.EncryptedPassword).HasMaxLength(500);
        builder.Property(c => c.EncryptedApiKey).HasMaxLength(500);
        builder.Property(c => c.GatewayBaseUrl).HasMaxLength(500);
        builder.Property(c => c.InvoiceSeriesPrefix).IsRequired().HasMaxLength(3);
    }
}
