using EstokDemo.API.Services;
using EstokDemo.Core.Entities;
using EstokDemo.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EstokDemo.Tests.Unit.Services;

public class DemoDataSeederTests : IDisposable
{
    private readonly ApplicationDbContext _context;
    private readonly DemoDataSeeder _seeder;

    public DemoDataSeederTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        _context = new ApplicationDbContext(options);
        var logger = NullLogger<DemoDataSeeder>.Instance;
        _seeder = new DemoDataSeeder(_context, logger);
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    [Fact]
    public async Task SeedAsync_ShouldCreateCategories_WhenDatabaseIsEmpty()
    {
        // Act
        await _seeder.SeedAsync();

        // Assert
        var categories = await _context.Categories.ToListAsync();
        Assert.True(categories.Count >= 3);
        Assert.Contains(categories, c => c.Name == "Elektronik");
        Assert.Contains(categories, c => c.Name == "Gida" || c.Name == "Gıda");
        Assert.Contains(categories, c => c.Name == "Giyim");
    }

    [Fact]
    public async Task SeedAsync_ShouldCreate5Warehouses()
    {
        await _seeder.SeedAsync();

        var warehouses = await _context.Warehouses.ToListAsync();
        Assert.True(warehouses.Count >= 5);
        Assert.Contains(warehouses, w => w.Code == "DEPO-001");
        Assert.Contains(warehouses, w => w.Code == "DEPO-005");
        Assert.All(warehouses, w => Assert.False(string.IsNullOrWhiteSpace(w.Address)));
    }

    [Fact]
    public async Task SeedAsync_ShouldCreateAtLeast30Products()
    {
        await _seeder.SeedAsync();

        var products = await _context.Products.ToListAsync();
        Assert.Equal(134, products.Count);
    }

    [Fact]
    public async Task SeedAsync_ShouldCreateProducts_WithCorrectCategories()
    {
        // Act
        await _seeder.SeedAsync();

        // Assert
        var products = await _context.Products.Include(p => p.Category).ToListAsync();
        Assert.Equal(134, products.Count);
        Assert.Contains(products, p => p.Code.Value.StartsWith("LDR-"));
        Assert.True(products.GroupBy(p => p.CategoryId).Max(g => g.Count()) >= 4);
    }

    [Fact]
    public async Task SeedAsync_ShouldCreateStockLevels()
    {
        // Act
        await _seeder.SeedAsync();

        // Assert
        var stockLevels = await _context.Set<StockLevel>().ToListAsync();
        Assert.True(stockLevels.Count > 0);
        Assert.All(stockLevels, sl => Assert.True(sl.Quantity > 0));
    }

    [Fact]
    public async Task SeedAsync_ShouldCreateStockMovements()
    {
        // Act
        await _seeder.SeedAsync();

        // Assert
        var movements = await _context.StockMovements.ToListAsync();
        Assert.True(movements.Count > 0);

        // Farkli hareket tipleri olmali
        Assert.Contains(movements, m => m.MovementType == MovementType.In);
        Assert.Contains(movements, m => m.MovementType == MovementType.Out);
        Assert.Contains(movements, m => m.MovementType == MovementType.Transfer);
        Assert.Contains(movements, m => m.MovementType == MovementType.Adjustment);
        Assert.All(
            movements.Where(m => m.MovementType == MovementType.Adjustment),
            movement =>
            {
                Assert.NotNull(movement.QuantityDelta);
                Assert.Equal(movement.Quantity, Math.Abs(movement.QuantityDelta!.Value));
            });
        Assert.Contains(movements, m => m.MovementType == MovementType.Return);
    }

    [Fact]
    public async Task SeedAsync_ShouldUpdateProductStockQuantities()
    {
        // Act
        await _seeder.SeedAsync();

        // Assert
        var products = await _context.Products.ToListAsync();
        Assert.All(products, p => Assert.True(p.StockQuantity > 0,
            $"Urun {p.Name} (Id={p.Id}) icin StockQuantity 0'dan buyuk olmali."));
    }

    [Fact]
    public async Task SeedAsync_ShouldBeIdempotent_WhenCalledTwice()
    {
        // Act
        await _seeder.SeedAsync();
        var firstRunProductCount = await _context.Products.CountAsync();

        await _seeder.SeedAsync();
        var secondRunProductCount = await _context.Products.CountAsync();

        // Assert
        Assert.Equal(firstRunProductCount, secondRunProductCount);
    }

    [Fact]
    public async Task SeedAsync_ShouldNotSeed_WhenProductsExist()
    {
        // Arrange - onceden bir urun ekle
        _context.Categories.Add(new Category { Id = 1, Name = "Test", IsActive = true, CreatedAt = DateTime.UtcNow });
        _context.Products.Add(new Product
        {
            Code = "EXISTING-001",
            Name = "Existing Product",
            CategoryId = 1,
            UnitPrice = EstokDemo.Core.Domain.ValueObjects.Money.CreateTurkishLira(100),
            MinStockLevel = 5,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        });
        await _context.SaveChangesAsync();

        // Act
        await _seeder.SeedAsync();

        // Assert - sadece 1 urun olmali (seed calismamal)
        var products = await _context.Products.ToListAsync();
        Assert.Single(products);
        Assert.Equal("Existing Product", products.First().Name);
    }

    [Fact]
    public async Task SeedAsync_ShouldCreateWarehousesWithCorrectAddresses()
    {
        // Act
        await _seeder.SeedAsync();

        // Assert
        var warehouses = await _context.Warehouses.ToListAsync();
        var anaDepo = warehouses.First(w => w.Code == "DEPO-001");
        var subeDepo = warehouses.First(w => w.Code == "DEPO-002");
        var eticaretDepo = warehouses.First(w => w.Code == "DEPO-003");

        Assert.Contains("Tuzla", anaDepo.Name);
        Assert.Contains("Ostim", subeDepo.Name);
        Assert.Contains("Esenyurt", eticaretDepo.Name);
        Assert.NotNull(anaDepo.Address);
        Assert.NotNull(subeDepo.Address);
        Assert.NotNull(eticaretDepo.Address);
    }

    [Fact]
    public async Task SeedAsync_ShouldCreateTransferMovements_WithDestinationWarehouse()
    {
        // Act
        await _seeder.SeedAsync();

        // Assert
        var transfers = await _context.StockMovements
            .Where(m => m.MovementType == MovementType.Transfer)
            .ToListAsync();

        Assert.True(transfers.Count > 0);
        Assert.All(transfers, t => Assert.NotNull(t.DestinationWarehouseId));
    }

    [Fact]
    public async Task SeedAsync_ShouldCreateProducts_WithUniqueCodes()
    {
        // Act
        await _seeder.SeedAsync();

        // Assert
        var products = await _context.Products.ToListAsync();
        var codes = products.Select(p => p.Code.Value).ToList();
        Assert.Equal(codes.Count, codes.Distinct().Count());
    }

    [Fact]
    public async Task SeedAsync_ShouldCreateProducts_WithPositivePrices()
    {
        // Act
        await _seeder.SeedAsync();

        // Assert
        var products = await _context.Products.ToListAsync();
        Assert.All(products, p => Assert.True(p.UnitPrice.Amount > 0,
            $"Urun {p.Name} icin fiyat 0'dan buyuk olmali."));
    }

    [Fact]
    public async Task SeedAsync_AllProducts_ShouldBeActive()
    {
        // Act
        await _seeder.SeedAsync();

        // Assert
        var products = await _context.Products.ToListAsync();
        Assert.All(products, p => Assert.True(p.IsActive));
    }

    [Fact]
    public async Task SeedAsync_AllWarehouses_ShouldBeActive()
    {
        await _seeder.SeedAsync();

        var warehouses = await _context.Warehouses.ToListAsync();
        Assert.All(warehouses, w => Assert.True(w.IsActive));
    }

    [Fact]
    public async Task SeedAsync_ShouldCreateStaffUsers_WithRolePermissions()
    {
        await _seeder.SeedAsync();

        var users = await _context.Users.ToListAsync();
        Assert.Contains(users, u => u.Username == "admin");
        Assert.Contains(users, u => u.Role == UserRole.Sales && !string.IsNullOrEmpty(u.PermissionsJson));
        Assert.Contains(users, u => u.Role == UserRole.SeniorSales);
        Assert.Contains(users, u => u.Role == UserRole.Warehouse);
        Assert.Contains(users, u => u.Role == UserRole.SeniorWarehouse);
        Assert.True(users.Count >= 6);
    }

    [Fact]
    public async Task SeedAsync_ShouldCreateCustomersAndYearOfOrders()
    {
        await _seeder.SeedAsync();

        var customers = await _context.Customers.ToListAsync();
        Assert.True(customers.Count >= 18);
        Assert.All(customers, c => Assert.False(string.IsNullOrWhiteSpace(c.City)));

        var orders = await _context.SalesOrders.ToListAsync();
        Assert.True(orders.Count >= 50);
        var span = orders.Max(o => o.CreatedAt) - orders.Min(o => o.CreatedAt);
        Assert.True(span.TotalDays >= 250, $"Sipariş yayılımı {span.TotalDays:0} gün");

        var invoices = await _context.Invoices.ToListAsync();
        Assert.True(invoices.Count >= 30);
        Assert.Contains(orders, o => o.Status == OrderStatus.Draft);
        Assert.Contains(orders, o => o.Status == OrderStatus.Confirmed);
        Assert.Contains(orders, o => o.Status == OrderStatus.Cancelled);
    }

    [Fact]
    public async Task SeedAsync_ShouldCreateCompanyProfile()
    {
        await _seeder.SeedAsync();

        var company = await _context.CompanyProfiles.FirstOrDefaultAsync();
        Assert.NotNull(company);
        Assert.False(string.IsNullOrWhiteSpace(company!.CompanyTitle));
        Assert.False(string.IsNullOrWhiteSpace(company.StreetName));
    }
}
