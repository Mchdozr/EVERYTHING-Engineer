using EstokDemo.Core.Domain.Services;
using EstokDemo.Core.Domain.ValueObjects;
using EstokDemo.Core.Entities;
using EstokDemo.Core.Interfaces;
using Moq;
using Xunit;

namespace EstokDemo.Tests.Unit.Domain.Services;

/// <summary>
/// Inventory service regression tests — bug-hunt fix coverage:
///   HIGH-1: AdjustStockAsync recorded movement Quantity = absolute, must be |delta|.
///   HIGH-2: ProcessStockMovementAsync did not persist StockMovement row.
/// </summary>
public class InventoryServiceTests
{
    private readonly Mock<IProductRepository> _productRepo = new();
    private readonly Mock<IStockMovementRepository> _movementRepo = new();
    private readonly Mock<IWarehouseRepository> _warehouseRepo = new();
    private readonly Mock<IUnitOfWork> _uow = new();

    private InventoryService Create() =>
        new(_productRepo.Object, _movementRepo.Object, _warehouseRepo.Object, _uow.Object);

    private static Product BuildProductWithStock(int productId, int warehouseId, int quantity)
    {
        var product = new Product
        {
            Id = productId,
            Code = ProductCode.Create($"P-{productId:D3}"),
            Name = $"Product {productId}",
            CategoryId = 1,
            UnitPrice = Money.CreateTurkishLira(10),
            IsActive = true
        };
        product.ReceiveStock(warehouseId, quantity);
        return product;
    }

    [Fact]
    public async Task AdjustStockAsync_WhenIncreasing_RecordsDeltaAsQuantity()
    {
        const int productId = 7;
        const int warehouseId = 1;
        var product = BuildProductWithStock(productId, warehouseId, 30);

        _productRepo.Setup(r => r.GetByIdAsync(productId)).ReturnsAsync(product);
        _warehouseRepo.Setup(r => r.GetByIdAsync(warehouseId))
            .ReturnsAsync(new Warehouse { Id = warehouseId, Name = "Main" });

        StockMovement? captured = null;
        _movementRepo.Setup(r => r.AddAsync(It.IsAny<StockMovement>()))
            .Callback<StockMovement>(m => captured = m)
            .ReturnsAsync((StockMovement m) => m);

        var result = await Create().AdjustStockAsync(productId, warehouseId, actualQuantity: 50, userId: 1, notes: null);

        Assert.True(result.Success);
        Assert.NotNull(captured);
        Assert.Equal(MovementType.Adjustment, captured!.MovementType);
        Assert.Equal(20, captured.Quantity); // delta = 50 - 30
        Assert.Equal(20, captured.QuantityDelta);
    }

    [Fact]
    public async Task AdjustStockAsync_WhenDecreasing_RecordsAbsoluteDeltaAsQuantity()
    {
        const int productId = 8;
        const int warehouseId = 1;
        var product = BuildProductWithStock(productId, warehouseId, 30);

        _productRepo.Setup(r => r.GetByIdAsync(productId)).ReturnsAsync(product);
        _warehouseRepo.Setup(r => r.GetByIdAsync(warehouseId))
            .ReturnsAsync(new Warehouse { Id = warehouseId, Name = "Main" });

        StockMovement? captured = null;
        _movementRepo.Setup(r => r.AddAsync(It.IsAny<StockMovement>()))
            .Callback<StockMovement>(m => captured = m)
            .ReturnsAsync((StockMovement m) => m);

        var result = await Create().AdjustStockAsync(productId, warehouseId, actualQuantity: 12, userId: 1, notes: "sayim");

        Assert.True(result.Success);
        Assert.NotNull(captured);
        Assert.Equal(18, captured!.Quantity); // |12 - 30|
        Assert.Equal(-18, captured.QuantityDelta);
    }

    [Fact]
    public async Task AdjustStockAsync_NoChange_ReturnsFailureWithoutMovement()
    {
        const int productId = 9;
        const int warehouseId = 1;
        var product = BuildProductWithStock(productId, warehouseId, 30);

        _productRepo.Setup(r => r.GetByIdAsync(productId)).ReturnsAsync(product);
        _warehouseRepo.Setup(r => r.GetByIdAsync(warehouseId))
            .ReturnsAsync(new Warehouse { Id = warehouseId, Name = "Main" });

        var result = await Create().AdjustStockAsync(productId, warehouseId, actualQuantity: 30, userId: 1, notes: null);

        Assert.False(result.Success);
        _movementRepo.Verify(r => r.AddAsync(It.IsAny<StockMovement>()), Times.Never);
    }

    [Fact]
    public async Task ProcessStockMovementAsync_PersistsStockMovementRow()
    {
        const int productId = 10;
        const int warehouseId = 1;
        var product = BuildProductWithStock(productId, warehouseId, 5);

        _productRepo.Setup(r => r.GetByIdAsync(productId)).ReturnsAsync(product);

        StockMovement? captured = null;
        _movementRepo.Setup(r => r.AddAsync(It.IsAny<StockMovement>()))
            .Callback<StockMovement>(m => captured = m)
            .ReturnsAsync((StockMovement m) => m);

        var movement = new StockMovement
        {
            ProductId = productId,
            WarehouseId = warehouseId,
            MovementType = MovementType.In,
            Quantity = 7,
            UserId = 1
        };

        await Create().ProcessStockMovementAsync(movement);

        Assert.NotNull(captured);
        Assert.Equal(productId, captured!.ProductId);
        Assert.Equal(7, captured.Quantity);
        _movementRepo.Verify(r => r.AddAsync(It.IsAny<StockMovement>()), Times.Once);
    }

    // ==================== Rezervasyon bütünlüğü (manuel çıkış / sayım rezerveye dokunmaz) ====================

    [Fact]
    public async Task IssueStockAsync_ManualOut_ShouldNotConsumeReservation()
    {
        // Arrange — 100 stok, 30 rezerve (başka siparişin). Manuel çıkış 40 → yalnızca kullanılabilirden (70) düşer.
        const int productId = 20;
        const int warehouseId = 1;
        var product = BuildProductWithStock(productId, warehouseId, 100);
        product.ReserveStock(warehouseId, 30, "Başka siparişin rezervasyonu");

        _productRepo.Setup(r => r.GetByIdAsync(productId)).ReturnsAsync(product);
        _warehouseRepo.Setup(r => r.GetByIdAsync(warehouseId))
            .ReturnsAsync(new Warehouse { Id = warehouseId, Name = "Main" });
        _movementRepo.Setup(r => r.AddAsync(It.IsAny<StockMovement>()))
            .ReturnsAsync((StockMovement m) => m);

        // Act
        var result = await Create().IssueStockAsync(productId, warehouseId, quantity: 40, userId: 1, notes: "Manuel çıkış");

        // Assert — rezervasyon korunur
        Assert.True(result.Success);
        var sl = product.StockLevels.First();
        Assert.Equal(60, sl.Quantity);          // 100 - 40
        Assert.Equal(30, sl.ReservedQuantity);  // dokunulmadı
        Assert.Equal(30, sl.AvailableQuantity);
    }

    [Fact]
    public async Task IssueStockAsync_ManualOut_ExceedingAvailable_ShouldFailWithoutTouchingReservation()
    {
        // Arrange — 100 stok, 30 rezerve (70 kullanılabilir). Manuel çıkış 80 → reddedilmeli (rezerve yenmez).
        const int productId = 21;
        const int warehouseId = 1;
        var product = BuildProductWithStock(productId, warehouseId, 100);
        product.ReserveStock(warehouseId, 30, "Başka siparişin rezervasyonu");

        _productRepo.Setup(r => r.GetByIdAsync(productId)).ReturnsAsync(product);
        _warehouseRepo.Setup(r => r.GetByIdAsync(warehouseId))
            .ReturnsAsync(new Warehouse { Id = warehouseId, Name = "Main" });

        // Act — IssueStockAsync exception'ı yakalayıp CreateFailure döner (500 değil, temiz hata)
        var result = await Create().IssueStockAsync(productId, warehouseId, quantity: 80, userId: 1, notes: "Manuel çıkış");

        // Assert
        Assert.False(result.Success);
        var sl = product.StockLevels.First();
        Assert.Equal(100, sl.Quantity);         // değişmedi
        Assert.Equal(30, sl.ReservedQuantity);  // değişmedi
        _movementRepo.Verify(r => r.AddAsync(It.IsAny<StockMovement>()), Times.Never);
    }

    [Fact]
    public async Task AdjustStockAsync_NegativeAdjustment_ShouldNotConsumeReservation()
    {
        // Arrange — 100 stok, 40 rezerve (60 kullanılabilir). Sayımı 70'e düşür (delta -30) → kullanılabilirden düşer.
        const int productId = 22;
        const int warehouseId = 1;
        var product = BuildProductWithStock(productId, warehouseId, 100);
        product.ReserveStock(warehouseId, 40, "Sipariş rezervasyonu");

        _productRepo.Setup(r => r.GetByIdAsync(productId)).ReturnsAsync(product);
        _warehouseRepo.Setup(r => r.GetByIdAsync(warehouseId))
            .ReturnsAsync(new Warehouse { Id = warehouseId, Name = "Main" });
        _movementRepo.Setup(r => r.AddAsync(It.IsAny<StockMovement>()))
            .ReturnsAsync((StockMovement m) => m);

        // Act
        var result = await Create().AdjustStockAsync(productId, warehouseId, actualQuantity: 70, userId: 1, notes: "sayım");

        // Assert — rezervasyon korunur
        Assert.True(result.Success);
        var sl = product.StockLevels.First();
        Assert.Equal(70, sl.Quantity);          // 100 - 30
        Assert.Equal(40, sl.ReservedQuantity);  // dokunulmadı
        Assert.Equal(30, sl.AvailableQuantity);
    }

    [Fact]
    public async Task AdjustStockAsync_CountBelowReserved_ShouldRecordCountAndKeepReservation()
    {
        // FON-14: 100 stok, 40 rezerve. Sayımda 30 çıktı (rezervenin altında). Eskiden "Yetersiz
        // kullanılabilir stok" ile reddediliyordu ve sistem fiziksel gerçeklikten kopuyordu; sayım
        // artık kaydedilir, rezervasyon korunur (kullanılabilir -10) ve açık olay olarak bildirilir.
        const int productId = 23;
        const int warehouseId = 1;
        var product = BuildProductWithStock(productId, warehouseId, 100);
        product.ReserveStock(warehouseId, 40, "Sipariş rezervasyonu");

        _productRepo.Setup(r => r.GetByIdAsync(productId)).ReturnsAsync(product);
        _warehouseRepo.Setup(r => r.GetByIdAsync(warehouseId))
            .ReturnsAsync(new Warehouse { Id = warehouseId, Name = "Main" });
        StockMovement? captured = null;
        _movementRepo.Setup(r => r.AddAsync(It.IsAny<StockMovement>()))
            .Callback<StockMovement>(m => captured = m)
            .ReturnsAsync((StockMovement m) => m);

        // Act
        var result = await Create().AdjustStockAsync(productId, warehouseId, actualQuantity: 30, userId: 1, notes: "sayım");

        // Assert
        Assert.True(result.Success, result.ErrorMessage);
        var sl = product.StockLevels.First();
        Assert.Equal(30, sl.Quantity);
        Assert.Equal(40, sl.ReservedQuantity);
        Assert.Equal(-70, captured!.QuantityDelta);
        Assert.Contains(product.DomainEvents, e => e is EstokDemo.Core.Domain.Events.StockCountShortageEvent { Shortage: 10 });
    }

    [Fact]
    public async Task TransferStockAsync_ShouldNotConsumeReservation()
    {
        // Arrange — kaynakta 100 stok, 30 rezerve (başka siparişin). 50 transfer → yalnızca kullanılabilirden (70) düşer.
        const int productId = 24;
        const int sourceId = 1;
        const int destinationId = 2;
        var product = BuildProductWithStock(productId, sourceId, 100);
        product.ReserveStock(sourceId, 30, "Başka siparişin rezervasyonu");

        _productRepo.Setup(r => r.GetByIdAsync(productId)).ReturnsAsync(product);
        _warehouseRepo.Setup(r => r.GetByIdAsync(sourceId))
            .ReturnsAsync(new Warehouse { Id = sourceId, Name = "Main" });
        _warehouseRepo.Setup(r => r.GetByIdAsync(destinationId))
            .ReturnsAsync(new Warehouse { Id = destinationId, Name = "Secondary" });
        _movementRepo.Setup(r => r.AddAsync(It.IsAny<StockMovement>()))
            .ReturnsAsync((StockMovement m) => m);

        // Act
        var result = await Create().TransferStockAsync(productId, sourceId, destinationId, quantity: 50, userId: 1, notes: "Transfer");

        // Assert — rezervasyon kaynakta kalır
        Assert.True(result.Success);
        var source = product.StockLevels.Single(s => s.WarehouseId == sourceId);
        Assert.Equal(50, source.Quantity);          // 100 - 50
        Assert.Equal(30, source.ReservedQuantity);  // dokunulmadı
        Assert.Equal(20, source.AvailableQuantity);
        var destination = product.StockLevels.Single(s => s.WarehouseId == destinationId);
        Assert.Equal(50, destination.Quantity);
        Assert.Equal(0, destination.ReservedQuantity);
    }

    [Fact]
    public async Task TransferStockAsync_ExceedingAvailable_ShouldFailWithoutTouchingReservation()
    {
        // Arrange — kaynakta 100 stok, 30 rezerve (70 kullanılabilir). 80 transfer → reddedilmeli (rezerve taşınamaz).
        const int productId = 25;
        const int sourceId = 1;
        const int destinationId = 2;
        var product = BuildProductWithStock(productId, sourceId, 100);
        product.ReserveStock(sourceId, 30, "Başka siparişin rezervasyonu");

        _productRepo.Setup(r => r.GetByIdAsync(productId)).ReturnsAsync(product);
        _warehouseRepo.Setup(r => r.GetByIdAsync(sourceId))
            .ReturnsAsync(new Warehouse { Id = sourceId, Name = "Main" });
        _warehouseRepo.Setup(r => r.GetByIdAsync(destinationId))
            .ReturnsAsync(new Warehouse { Id = destinationId, Name = "Secondary" });

        // Act
        var result = await Create().TransferStockAsync(productId, sourceId, destinationId, quantity: 80, userId: 1, notes: "Transfer");

        // Assert
        Assert.False(result.Success);
        var source = product.StockLevels.Single(s => s.WarehouseId == sourceId);
        Assert.Equal(100, source.Quantity);         // değişmedi
        Assert.Equal(30, source.ReservedQuantity);  // değişmedi
        Assert.DoesNotContain(product.StockLevels, s => s.WarehouseId == destinationId && s.Quantity > 0);
        _movementRepo.Verify(r => r.AddAsync(It.IsAny<StockMovement>()), Times.Never);
    }
}
