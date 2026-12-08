using EstokDemo.Core.Domain.ValueObjects;
using EstokDemo.Core.Entities;
using EstokDemo.Infrastructure.Data;
using EstokDemo.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EstokDemo.Tests.Unit.Infrastructure.Repositories;

/// <summary>
/// Batch 6 fix#8 — ürün kodu benzersizlik kontrolünün aktif/pasif ayrımı.
/// CodeExistsAsync global (pasif dahil) kalır; CodeExistsActiveAsync yalnızca
/// aktif ürünleri sayar, böylece servis kullanıcıya net mesaj verir.
/// </summary>
public class ProductRepositoryCodeUniquenessTests : IDisposable
{
    private readonly ApplicationDbContext _ctx;

    public ProductRepositoryCodeUniquenessTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        _ctx = new ApplicationDbContext(options);
    }

    public void Dispose() => _ctx.Dispose();

    private static Product NewProduct(string code, bool isActive)
    {
        return new Product
        {
            Code = ProductCode.Create(code),
            Name = $"Product {code}",
            CategoryId = 1,
            UnitPrice = Money.CreateTurkishLira(50),
            MinStockLevel = 0,
            IsActive = isActive
        };
    }

    [Fact]
    public async Task CodeExistsActiveAsync_OnlyInactiveConflict_ReturnsFalse()
    {
        // Arrange — yalnızca PASİF bir üründe 'SKU-REUSE' kodu var.
        _ctx.Products.Add(NewProduct("SKU-REUSE", isActive: false));
        await _ctx.SaveChangesAsync();
        var repo = new ProductRepository(_ctx);

        // Act + Assert — aktif kontrol false (kod aktif bir üründe yok),
        // global kontrol true (pasif üründe var). Servis bu farkla net mesaj üretir.
        Assert.False(await repo.CodeExistsActiveAsync("SKU-REUSE"));
        Assert.True(await repo.CodeExistsAsync("SKU-REUSE"));
    }

    [Fact]
    public async Task CodeExistsActiveAsync_ActiveConflict_ReturnsTrue()
    {
        // Arrange — AKTİF bir üründe 'SKU-ACTIVE' kodu var (regresyon koruması).
        _ctx.Products.Add(NewProduct("SKU-ACTIVE", isActive: true));
        await _ctx.SaveChangesAsync();
        var repo = new ProductRepository(_ctx);

        Assert.True(await repo.CodeExistsActiveAsync("SKU-ACTIVE"));
        Assert.True(await repo.CodeExistsAsync("SKU-ACTIVE"));
    }

    [Fact]
    public async Task BarcodeExistsAsync_IsGlobal_AndExcludesSelf()
    {
        // İÇE-02 — barkod unique index'i pasif ürünleri de kapsar; ön kontrol de global olmalı.
        var inactive = NewProduct("SKU-BC-1", isActive: false);
        inactive.Barcode = Barcode.Create("8690000000009");
        _ctx.Products.Add(inactive);
        await _ctx.SaveChangesAsync();
        var repo = new ProductRepository(_ctx);

        Assert.True(await repo.BarcodeExistsAsync("8690000000009"));
        Assert.True(await repo.BarcodeExistsAsync(" 8690000000009 "));
        Assert.False(await repo.BarcodeExistsAsync("8690000000009", excludeId: inactive.Id));
        Assert.False(await repo.BarcodeExistsAsync("8690000000016"));
    }
}
