using EstokDemo.Tests.Unit.Common;
using EstokDemo.Application.DTOs;
using EstokDemo.Application.Services;
using EstokDemo.Core.Domain.Events;
using EstokDemo.Core.Entities;
using EstokDemo.Infrastructure.Data;
using EstokDemo.Infrastructure.Repositories;
using EstokDemo.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace EstokDemo.Tests.Unit.Application.Services;

/// <summary>
/// InMemory EF ile CreateProductAsync tam akisi — 500 / bildirim zinciri regresyonu.
/// </summary>
public class ProductServiceCreateIntegrationTests : IDisposable
{
    private readonly ApplicationDbContext _ctx;

    public ProductServiceCreateIntegrationTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        _ctx = new ApplicationDbContext(options);
        TestUnits.AddDefaults(_ctx);
    }

    public void Dispose() => _ctx.Dispose();

    private ProductService CreateSut(ITelegramService? telegram = null)
    {
        var productRepo = new ProductRepository(_ctx);
        var categoryRepo = new CategoryRepository(_ctx);
        var mockDispatcher = new Mock<IDomainEventDispatcher>();
        mockDispatcher
            .Setup(d => d.DispatchAsync(It.IsAny<IDomainEvent>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        var uow = new UnitOfWork(_ctx, mockDispatcher.Object, NullLogger<UnitOfWork>.Instance);
        var mapper = new Mock<AutoMapper.IMapper>();
        mapper.Setup(m => m.Map<ProductDto>(It.IsAny<Product>())).Returns((Product p) => new ProductDto
        {
            Id = p.Id,
            Code = p.Code.Value,
            Name = p.Name,
            Description = p.Description,
            Barcode = p.Barcode?.Value,
            CategoryId = p.CategoryId,
            CategoryName = p.Category?.Name,
            UnitPrice = p.UnitPrice.Amount,
            StockQuantity = p.StockQuantity,
            MinStockLevel = p.MinStockLevel,
            IsActive = p.IsActive
        });
        var notificationRepo = new NotificationRepository(_ctx);
        var notificationService = new NotificationService(notificationRepo, telegram);
        return new ProductService(productRepo, categoryRepo, uow, mapper.Object, notificationService,
            new UnitOfMeasureRepository(_ctx));
    }

    [Fact]
    public async Task CreateProductAsync_MinStockZero_ShouldSucceed_AndNotThrow()
    {
        _ctx.Categories.Add(new Category
        {
            Id = 1,
            Name = "Cat",
            Description = "d",
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        });
        await _ctx.SaveChangesAsync();

        var sut = CreateSut();
        var dto = new CreateProductDto
        {
            Code = "SKU-ZERO-MIN",
            Name = "Test Urun",
            CategoryId = 1,
            UnitPrice = 10m,
            MinStockLevel = 0
        };

        var result = await sut.CreateProductAsync(dto);

        Assert.True(result.Id > 0);
        Assert.Equal("SKU-ZERO-MIN", result.Code);
        Assert.Equal(0, result.MinStockLevel);
        var notifCount = await _ctx.Notifications.CountAsync(n => n.EntityId == result.Id);
        Assert.Equal(0, notifCount);
    }

    [Fact]
    public async Task CreateProductAsync_MinStockPositive_AndStockZero_ShouldSucceed()
    {
        _ctx.Categories.Add(new Category
        {
            Id = 1,
            Name = "Cat",
            Description = "d",
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        });
        await _ctx.SaveChangesAsync();

        var sut = CreateSut();
        var dto = new CreateProductDto
        {
            Code = "SKU-LOW",
            Name = "Low",
            CategoryId = 1,
            UnitPrice = 1m,
            MinStockLevel = 5
        };

        var result = await sut.CreateProductAsync(dto);

        Assert.True(result.Id > 0);
        var notifCount = await _ctx.Notifications.CountAsync(n => n.EntityId == result.Id);
        Assert.True(notifCount >= 1);
    }
}
