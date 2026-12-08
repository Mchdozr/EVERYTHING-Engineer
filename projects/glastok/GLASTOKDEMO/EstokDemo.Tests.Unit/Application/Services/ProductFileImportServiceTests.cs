using EstokDemo.Tests.Unit.Common;
using EstokDemo.Application.DTOs;
using EstokDemo.Application.Services;
using EstokDemo.Core.Domain.Events;
using EstokDemo.Core.Domain.ValueObjects;
using EstokDemo.Core.Entities;
using EstokDemo.Infrastructure.Data;
using EstokDemo.Infrastructure.Repositories;
using EstokDemo.Infrastructure.Services;
using EstokDemo.Tests.Unit.Application.Imports;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace EstokDemo.Tests.Unit.Application.Services;

/// <summary>
/// InMemory EF ile ürün içe aktarma — satır bazlı hata raporlama regresyonları (İÇE-01/02/05).
/// </summary>
public class ProductFileImportServiceTests : IDisposable
{
    private const int CategoryId = 1;
    private readonly ApplicationDbContext _ctx;

    public ProductFileImportServiceTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        _ctx = new ApplicationDbContext(options);
        TestUnits.AddDefaults(_ctx);
        _ctx.Categories.Add(new Category
        {
            Id = CategoryId,
            Name = "Cat",
            Description = "d",
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        });
        _ctx.SaveChanges();
    }

    public void Dispose() => _ctx.Dispose();

    private ProductFileImportService CreateSut()
    {
        var productRepo = new ProductRepository(_ctx);
        var categoryRepo = new CategoryRepository(_ctx);
        var dispatcher = new Mock<IDomainEventDispatcher>();
        dispatcher
            .Setup(d => d.DispatchAsync(It.IsAny<IDomainEvent>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        var uow = new UnitOfWork(_ctx, dispatcher.Object, NullLogger<UnitOfWork>.Instance);
        var mapper = new Mock<AutoMapper.IMapper>();
        mapper.Setup(m => m.Map<ProductDto>(It.IsAny<Product>()))
            .Returns((Product p) => new ProductDto { Id = p.Id, Code = p.Code.Value, Name = p.Name });
        var notificationService = new NotificationService(new NotificationRepository(_ctx));
        var productService = new ProductService(productRepo, categoryRepo, uow, mapper.Object, notificationService,
            new UnitOfMeasureRepository(_ctx));
        return new ProductFileImportService(productService, categoryRepo, uow, new UnitOfMeasureRepository(_ctx));
    }

    private Product? FindByCode(string code)
        => _ctx.Products.AsNoTracking().AsEnumerable().SingleOrDefault(p => p.Code.Value == code);

    [Fact]
    public async Task DuplicateBarcodeInFile_ShouldFailOnlyThatRow()
    {
        var file = ProductFileParserTests.Excel(
            new object?[] { "Kod", "Ad", "Fiyat", "Barkod" },
            new object?[] { "D-1", "A", 10, "8690000000001" },
            new object?[] { "D-2", "B", 11, "8690000000001" },
            new object?[] { "D-3", "C", 12, null });

        var result = await CreateSut().ImportAsync(file, "dup.xlsx", CategoryId);

        Assert.Equal(2, result.ImportedCount);
        Assert.Equal(1, result.FailedCount);
        var failure = Assert.Single(result.Failures);
        Assert.Equal("D-2", failure.Code);
        Assert.Contains("barkod", failure.Error, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(FindByCode("D-3"));
    }

    [Fact]
    public async Task ExistingBarcode_ShouldBeRowError_AndLaterRowsImported()
    {
        // İÇE-02: barkod DB'de unique index'te patlıyor, 409 ile tüm içe aktarma yarıda kalıyordu.
        _ctx.Products.Add(new Product
        {
            Code = ProductCode.Create("EX-1"),
            Name = "Mevcut",
            CategoryId = CategoryId,
            UnitPrice = Money.CreateTurkishLira(10),
            Barcode = Barcode.Create("8690000000002"),
            IsActive = true
        });
        await _ctx.SaveChangesAsync();

        var file = ProductFileParserTests.Excel(
            new object?[] { "Kod", "Ad", "Fiyat", "Barkod" },
            new object?[] { "E-1", "Var olan barkod", 10, "8690000000002" },
            new object?[] { "E-2", "Sonraki satir", 11, null });

        var result = await CreateSut().ImportAsync(file, "dup2.xlsx", CategoryId);

        Assert.Equal(1, result.ImportedCount);
        var failure = Assert.Single(result.Failures);
        Assert.Equal("E-1", failure.Code);
        Assert.Contains("Barkod başka bir üründe kullanılıyor", failure.Error);
        Assert.Null(FindByCode("E-1"));
        Assert.NotNull(FindByCode("E-2"));
    }

    [Fact]
    public async Task ThreeDecimalNumericPrice_ShouldBeRoundedToKurus_NotMultiplied()
    {
        // İÇE-01: 0,125 TL → 125 TL kaydediliyordu. Fiyat kolonu decimal(18,2) → kuruşa yuvarlanır.
        var file = ProductFileParserTests.Excel(
            new object?[] { "Kod", "Ad", "Fiyat" },
            new object?[] { "F-1", "Serit Led metre", 0.125 },
            new object?[] { "F-2", "Kablo", 2.375 });

        var result = await CreateSut().ImportAsync(file, "fiyat.xlsx", CategoryId);

        Assert.Equal(2, result.ImportedCount);
        Assert.Equal(0.13m, FindByCode("F-1")!.UnitPrice.Amount);
        Assert.Equal(2.38m, FindByCode("F-2")!.UnitPrice.Amount);
    }

    [Fact]
    public async Task UnreadablePrice_ShouldBeRowError_NotZeroPriceProduct()
    {
        // İÇE-05: okunamayan fiyat sessizce 0 TL ürün oluşturuyordu.
        var file = ProductFileParserTests.Excel(
            new object?[] { "Kod", "Ad", "Fiyat" },
            new object?[] { "G-1", "Fiyatsiz", "fiyat sorunuz" },
            new object?[] { "G-2", "Fiyatli", 5 });

        var result = await CreateSut().ImportAsync(file, "fiyat.xlsx", CategoryId);

        Assert.Equal(1, result.ImportedCount);
        var failure = Assert.Single(result.Failures);
        Assert.Equal("G-1", failure.Code);
        Assert.Contains("Fiyat okunamadı", failure.Error);
        Assert.Null(FindByCode("G-1"));
    }

    [Fact]
    public async Task UnitColumn_MapsByCodeNameOrSymbol_UnknownUnitIsRowError()
    {
        // FON-18: birim sütunu (m, Metre, boş = adet); tanınmayan birim satır hatası.
        var file = ProductFileParserTests.Excel(
            new object?[] { "Kod", "Ad", "Fiyat", "Birim" },
            new object?[] { "U-1", "Serit LED", 12.4, "m" },
            new object?[] { "U-2", "Kablo", 3.2, "Metre" },
            new object?[] { "U-3", "Panel", 100, null },
            new object?[] { "U-4", "Bilinmeyen", 1, "kutu" });

        var result = await CreateSut().ImportAsync(file, "birim.xlsx", CategoryId);

        Assert.Equal(3, result.ImportedCount);
        Assert.Equal(1, result.FailedCount);
        Assert.Contains("Birim tanınmadı: kutu", result.Failures.Single().Error);
        Assert.Equal(TestUnits.Metre.Id, FindByCode("U-1")!.UnitId);
        Assert.Equal(TestUnits.Metre.Id, FindByCode("U-2")!.UnitId);
        Assert.Equal(TestUnits.Adet.Id, FindByCode("U-3")!.UnitId);
    }
}
