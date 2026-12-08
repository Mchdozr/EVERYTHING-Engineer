using EstokDemo.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace EstokDemo.Infrastructure.Data;

public class ApplicationDbContext : DbContext
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    public DbSet<Product> Products { get; set; }
    public DbSet<Category> Categories { get; set; }
    public DbSet<Warehouse> Warehouses { get; set; }
    public DbSet<StockMovement> StockMovements { get; set; }
    public DbSet<User> Users { get; set; }
    public DbSet<StockLevel> StockLevels { get; set; }
    public DbSet<AuditLog> AuditLogs { get; set; }
    public DbSet<RefreshToken> RefreshTokens { get; set; }
    public DbSet<Notification> Notifications { get; set; }
    public DbSet<NotificationRead> NotificationReads { get; set; }
    public DbSet<Customer> Customers { get; set; }
    public DbSet<SalesOrder> SalesOrders { get; set; }
    public DbSet<SalesOrderItem> SalesOrderItems { get; set; }
    public DbSet<Invoice> Invoices { get; set; }
    public DbSet<InvoiceItem> InvoiceItems { get; set; }
    public DbSet<CompanyProfile> CompanyProfiles { get; set; }
    public DbSet<EInvoiceOutbox> EInvoiceOutbox { get; set; }
    public DbSet<EInvoiceAuditLog> EInvoiceAuditLogs { get; set; }
    public DbSet<TelegramOutbox> TelegramOutbox { get; set; }
    public DbSet<DocumentCounter> DocumentCounters { get; set; }
    public DbSet<LoginAttempt> LoginAttempts { get; set; }
    public DbSet<IdempotencyRecord> IdempotencyRecords { get; set; }
    public DbSet<UnitOfMeasure> Units { get; set; }
    public DbSet<BusinessSettings> BusinessSettings { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Apply entity configurations
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);

        modelBuilder.Entity<User>(entity =>
        {
            entity.Property(u => u.PermissionsJson).HasColumnType("nvarchar(max)");
            entity.HasOne(u => u.CreatedBy)
                  .WithMany()
                  .HasForeignKey(u => u.CreatedById)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<StockMovement>(entity =>
        {
            entity.Property(s => s.CreatedByUsername).HasMaxLength(100);
            entity.Property(s => s.IpAddress).HasMaxLength(50);
        });

        // Seed data
        SeedData(modelBuilder);
    }

    private void SeedData(ModelBuilder modelBuilder)
    {
        // ÜRN-01: "Elektronik/Gıda/Giyim" tohum kategorileri kaldırıldı; her müşteri kurulumuna
        // ilgisiz demo kategorileri geliyordu (Id=1/2/3 HasData çakışma riski de bitti).
        // RemoveUnusedSeedCategories migration'ı kullanılmayanları siler; demo verisi
        // DemoDataSeeder.GetOrCreateCategoriesAsync ile kendi kategorilerini oluşturur.

        // Note: Admin user is now created at runtime via AdminInitializationService
        // using the ADMIN_PASSWORD environment variable for security.
        // See Program.cs -> InitializeAdminUserAsync()
    }
}

