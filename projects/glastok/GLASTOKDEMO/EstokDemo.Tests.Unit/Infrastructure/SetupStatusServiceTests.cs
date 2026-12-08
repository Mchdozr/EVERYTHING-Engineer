using EstokDemo.Core.Domain.ValueObjects;
using EstokDemo.Core.Entities;
using EstokDemo.Infrastructure.Data;
using EstokDemo.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EstokDemo.Tests.Unit.Infrastructure;

/// <summary>ÜRN-05: kurulum sihirbazı adımları veritabanındaki gerçek duruma göre hesaplanır.</summary>
public sealed class SetupStatusServiceTests
{
    [Fact]
    public async Task EmptyDatabase_IsIncomplete_ThenCompleteAfterRequiredSteps()
    {
        await using var context = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);
        var service = new SetupStatusService(context);

        var empty = await service.GetAsync(CancellationToken.None);
        Assert.Equal(0, empty.RequiredCompleted);
        Assert.False(empty.IsComplete);

        var category = new Category { Name = "Aydınlatma" };
        var warehouse = new Warehouse { Name = "Merkez" };
        context.AddRange(
            new CompanyProfile { CompanyTitle = "Deneme A.Ş.", TaxNumber = "1234567890", TaxOffice = "Tuzla", City = "İstanbul" },
            category,
            warehouse);
        await context.SaveChangesAsync();
        var product = new Product
        {
            Code = "P-1",
            Name = "Ürün",
            CategoryId = category.Id,
            UnitPrice = Money.CreateTurkishLira(10m),
            MinStockLevel = 0
        };
        context.Products.Add(product);
        await context.SaveChangesAsync();

        var withoutStock = await service.GetAsync(CancellationToken.None);
        Assert.Equal(4, withoutStock.RequiredCompleted);
        Assert.False(withoutStock.HasOpeningStock);

        product.ReceiveStock(warehouse.Id, 5);
        await context.SaveChangesAsync();

        var complete = await service.GetAsync(CancellationToken.None);
        Assert.True(complete.IsComplete);
        Assert.Equal(1, complete.WarehouseCount);
    }
}
