using EstokDemo.Application.Services;
using EstokDemo.Core.Domain.ValueObjects;
using EstokDemo.Core.Entities;
using EstokDemo.Core.Interfaces;
using EstokDemo.Infrastructure.Data;
using EstokDemo.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace EstokDemo.Tests.Unit.Infrastructure;

/// <summary>
/// FON-01 — genel arama ürünleri value object (.Value) LINQ'i yerine repository'nin
/// parametreli SQL araması üzerinden bulur; kategori/depo LINQ'i aynen kalır.
/// </summary>
public sealed class SearchServiceTests : IDisposable
{
    private readonly ApplicationDbContext _ctx;
    private readonly Mock<IProductRepository> _productRepo = new();

    public SearchServiceTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        _ctx = new ApplicationDbContext(options);
        _ctx.Categories.Add(new Category { Id = 1, Name = "Led Aydınlatma", IsActive = true, CreatedAt = DateTime.UtcNow });
        _ctx.Warehouses.Add(new Warehouse { Id = 1, Name = "Led Deposu", Code = "WH-LED", IsActive = true });
        _ctx.SaveChanges();
    }

    public void Dispose() => _ctx.Dispose();

    [Fact]
    public async Task SearchAsync_ShouldUseRepositoryForProducts_AndMapResults()
    {
        var product = new Product
        {
            Id = 7,
            Code = ProductCode.Create("LED-001"),
            Name = "Led Panel",
            CategoryId = 1,
            Category = new Category { Id = 1, Name = "Led Aydınlatma" },
            UnitPrice = Money.CreateTurkishLira(10),
            IsActive = true
        };
        _productRepo.Setup(r => r.SearchAsync("led", 5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { product });

        var result = await new SearchService(_ctx, _productRepo.Object).SearchAsync("  led ", 5, SearchPermissions.All);

        var found = Assert.Single(result.Products);
        Assert.Equal(7, found.Id);
        Assert.Equal("LED-001", found.Subtitle);
        Assert.Equal("Led Aydınlatma", found.Description);
        Assert.Single(result.Categories);
        Assert.Single(result.Warehouses);
        Assert.Equal(3, result.TotalCount);
    }

    [Fact]
    public async Task SearchAsync_WithoutProductPermission_ShouldNotQueryProducts()
    {
        var result = await new SearchService(_ctx, _productRepo.Object)
            .SearchAsync("led", 5, new SearchPermissions(Products: false, Categories: true, Warehouses: true));

        Assert.Empty(result.Products);
        _productRepo.Verify(r => r.SearchAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
