using EstokDemo.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EstokDemo.Infrastructure.Configurations;

public class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable("Customers");
        builder.HasKey(c => c.Id);

        builder.Property(c => c.Name).IsRequired().HasMaxLength(200);
        builder.Property(c => c.CompanyName).HasMaxLength(300);
        builder.Property(c => c.TaxNumber).HasMaxLength(20);
        builder.Property(c => c.TaxOffice).HasMaxLength(100);
        builder.Property(c => c.Phone).HasMaxLength(20);
        builder.Property(c => c.Email).HasMaxLength(200);
        builder.Property(c => c.Address).HasMaxLength(500);
        builder.Property(c => c.City).HasMaxLength(100);
        builder.Property(c => c.District).HasMaxLength(100);
        builder.Property(c => c.PostalCode).HasMaxLength(10);
        builder.Property(c => c.Notes).HasMaxLength(1000);
        builder.Property(c => c.EInvoiceAlias).HasMaxLength(100);
        builder.Property(c => c.RowVersion)
            .IsRowVersion()
            .IsConcurrencyToken();

        builder.HasIndex(c => c.TaxNumber)
            .HasFilter("[TaxNumber] IS NOT NULL");
        builder.HasIndex(c => c.Phone)
            .HasFilter("[Phone] IS NOT NULL");
        builder.HasIndex(c => new { c.IsActive, c.CreatedAt })
            .IsDescending(false, true)
            .HasDatabaseName("IX_Customers_IsActive_CreatedAt");
    }
}
