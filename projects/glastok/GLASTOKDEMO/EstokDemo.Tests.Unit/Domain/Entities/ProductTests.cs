using EstokDemo.Core.Domain.ValueObjects;
using EstokDemo.Core.Entities;
using Xunit;

namespace EstokDemo.Tests.Unit.Domain.Entities;

public class ProductTests
{
    private Product CreateValidProduct()
    {
        return new Product
        {
            Id = 1,
            Code = ProductCode.Create("TEST-001"),
            Name = "Test Product",
            Description = "Test Description",
            CategoryId = 1,
            UnitPrice = Money.CreateTurkishLira(100),
            MinStockLevel = 10,
            IsActive = true
        };
    }

    [Fact]
    public void Product_ShouldInitialize_WithDefaultValues()
    {
        // Act
        var product = new Product();

        // Assert
        Assert.Equal(0, product.Id);
        Assert.Equal(string.Empty, product.Name);
        Assert.True(product.IsActive);
        Assert.Equal(0, product.StockQuantity);
        Assert.Empty(product.StockLevels);
        Assert.Empty(product.DomainEvents);
    }

    [Fact]
    public void MinStockLevel_ShouldThrow_WhenNegative()
    {
        // Arrange
        var product = CreateValidProduct();

        // Act & Assert
        Assert.Throws<ArgumentException>(() => product.MinStockLevel = -1);
    }

    [Fact]
    public void MinStockLevel_ShouldAccept_ZeroOrPositive()
    {
        // Arrange
        var product = CreateValidProduct();

        // Act
        product.MinStockLevel = 0;
        Assert.Equal(0, product.MinStockLevel);

        product.MinStockLevel = 100;
        Assert.Equal(100, product.MinStockLevel);
    }

    [Fact]
    public void Update_ShouldThrow_WhenProductIsInactive()
    {
        // Arrange
        var product = CreateValidProduct();
        product.IsActive = false;

        // Act & Assert
        Assert.Throws<InvalidOperationException>(() =>
            product.Update(
                ProductCode.Create("NEW-001"),
                "New Name",
                null,
                null,
                1,
                Money.CreateTurkishLira(200),
                5));
    }

    [Fact]
    public void Update_ShouldThrow_WhenChangingCategoryWithStock()
    {
        // Arrange
        var product = CreateValidProduct();
        product.StockQuantity = 10;

        // Act & Assert
        Assert.Throws<InvalidOperationException>(() =>
            product.Update(
                ProductCode.Create("TEST-001"),
                "Test Product",
                null,
                null,
                2, // Different category
                Money.CreateTurkishLira(100),
                10));
    }

    [Fact]
    public void Update_ShouldSucceed_WhenValid()
    {
        // Arrange
        var product = CreateValidProduct();
        var newCode = ProductCode.Create("NEW-001");
        var newPrice = Money.CreateTurkishLira(200);

        // Act
        product.Update(newCode, "New Name", "New Description", null, 1, newPrice, 20);

        // Assert
        Assert.Equal("NEW-001", product.Code.Value);
        Assert.Equal("New Name", product.Name);
        Assert.Equal("New Description", product.Description);
        Assert.Equal(200, product.UnitPrice.Amount);
        Assert.Equal(20, product.MinStockLevel);
        Assert.NotNull(product.UpdatedAt);
    }

    [Fact]
    public void AdjustPrice_ShouldThrow_WhenInactive()
    {
        // Arrange
        var product = CreateValidProduct();
        product.IsActive = false;

        // Act & Assert
        Assert.Throws<InvalidOperationException>(() =>
            product.AdjustPrice(Money.CreateTurkishLira(200), "Test reason"));
    }

    [Fact]
    public void AdjustPrice_ShouldThrow_WhenReasonIsEmpty()
    {
        // Arrange
        var product = CreateValidProduct();

        // Act & Assert
        Assert.Throws<ArgumentException>(() =>
            product.AdjustPrice(Money.CreateTurkishLira(200), ""));
    }

    [Fact]
    public void AdjustPrice_ShouldRaiseDomainEvent()
    {
        // Arrange
        var product = CreateValidProduct();

        // Act
        product.AdjustPrice(Money.CreateTurkishLira(200), "Price increase");

        // Assert
        Assert.Single(product.DomainEvents);
        Assert.Equal(200, product.UnitPrice.Amount);
    }

    [Fact]
    public void Deactivate_ShouldThrow_WhenHasStock()
    {
        // Arrange
        var product = CreateValidProduct();
        product.StockQuantity = 10;

        // Act & Assert
        Assert.Throws<InvalidOperationException>(() =>
            product.Deactivate("Test reason"));
    }

    [Fact]
    public void Deactivate_ShouldThrow_WhenReasonIsEmpty()
    {
        // Arrange
        var product = CreateValidProduct();

        // Act & Assert
        Assert.Throws<ArgumentException>(() =>
            product.Deactivate(""));
    }

    [Fact]
    public void Deactivate_ShouldSucceed_WhenNoStock()
    {
        // Arrange
        var product = CreateValidProduct();
        product.StockQuantity = 0;

        // Act
        product.Deactivate("No longer needed");

        // Assert
        Assert.False(product.IsActive);
    }

    [Fact]
    public void IsStockCritical_ShouldReturnTrue_WhenBelowMinimum()
    {
        // Arrange
        var product = CreateValidProduct();
        product.MinStockLevel = 10;
        product.StockQuantity = 5;

        // Act & Assert
        Assert.True(product.IsStockCritical());
    }

    [Fact]
    public void IsStockCritical_ShouldReturnFalse_WhenAboveMinimum()
    {
        // Arrange
        var product = CreateValidProduct();
        product.MinStockLevel = 10;
        product.StockQuantity = 20;

        // Act & Assert
        Assert.False(product.IsStockCritical());
    }

    [Theory]
    [InlineData(0, 0, false)]   // minimum tanımsız → eşik yok
    [InlineData(5, 5, false)]   // minimumda → düşük değil ("altına düşünce uyarı")
    [InlineData(4, 5, true)]
    [InlineData(0, 5, true)]
    [InlineData(10, 5, false)]
    public void IsStockCritical_UsesSingleThresholdDefinition(int stock, int min, bool expected)
    {
        // FON-12: raporlar "<=" ile 0/0 ürünleri de düşük sayıyordu; bildirim tarafı ayrı tanım kullanıyordu.
        var product = CreateValidProduct();
        product.MinStockLevel = min;
        product.StockQuantity = stock;

        Assert.Equal(expected, product.IsStockCritical());
        Assert.Equal(expected, EstokDemo.Core.StockThreshold.IsLow(stock, min));
    }

    [Fact]
    public void IsStockCritical_ShouldReturnFalse_WhenInactive()
    {
        // Arrange
        var product = CreateValidProduct();
        product.IsActive = false;
        product.MinStockLevel = 10;
        product.StockQuantity = 5;

        // Act & Assert
        Assert.False(product.IsStockCritical());
    }

    [Fact]
    public void HasSufficientStock_ShouldReturnFalse_WhenInactive()
    {
        // Arrange
        var product = CreateValidProduct();
        product.IsActive = false;
        product.StockQuantity = 100;

        // Act & Assert
        Assert.False(product.HasSufficientStock(10));
    }

    [Fact]
    public void HasSufficientStock_ShouldReturnTrue_WhenSufficient()
    {
        // Arrange
        var product = CreateValidProduct();
        product.StockQuantity = 100;

        // Act & Assert
        Assert.True(product.HasSufficientStock(50));
    }

    [Fact]
    public void HasSufficientStock_ShouldReturnFalse_WhenInsufficient()
    {
        // Arrange
        var product = CreateValidProduct();
        product.StockQuantity = 10;

        // Act & Assert
        Assert.False(product.HasSufficientStock(50));
    }

    [Fact]
    public void CalculateTotalStockValue_ShouldReturnCorrectValue()
    {
        // Arrange
        var product = CreateValidProduct();
        product.UnitPrice = Money.CreateTurkishLira(100);
        product.StockQuantity = 10;

        // Act
        var totalValue = product.CalculateTotalStockValue();

        // Assert
        Assert.Equal(1000, totalValue.Amount);
    }

    [Fact]
    public void ClearDomainEvents_ShouldClearAllEvents()
    {
        // Arrange
        var product = CreateValidProduct();
        product.AdjustPrice(Money.CreateTurkishLira(200), "Test");
        Assert.Single(product.DomainEvents);

        // Act
        product.ClearDomainEvents();

        // Assert
        Assert.Empty(product.DomainEvents);
    }

    // ==================== STOCK RESERVATION TESTS ====================

    [Fact]
    public void ReserveStock_ShouldIncreaseReservedQuantity()
    {
        // Arrange
        var product = CreateValidProduct();
        product.ReceiveStock(warehouseId: 1, quantity: 100);
        var stockLevel = product.StockLevels.First();

        // Act
        product.ReserveStock(warehouseId: 1, quantity: 30);

        // Assert
        Assert.Equal(30, stockLevel.ReservedQuantity);
        Assert.Equal(100, stockLevel.Quantity);
        Assert.Equal(70, stockLevel.AvailableQuantity);
    }

    [Fact]
    public void ReserveStock_ShouldThrow_WhenInsufficientAvailable()
    {
        // Arrange
        var product = CreateValidProduct();
        product.ReceiveStock(warehouseId: 1, quantity: 50);

        // Act & Assert
        Assert.Throws<InvalidOperationException>(() =>
            product.ReserveStock(warehouseId: 1, quantity: 60));
    }

    [Fact]
    public void ReserveStock_ShouldThrow_WhenStockLevelNotFound()
    {
        // Arrange
        var product = CreateValidProduct();

        // Act & Assert
        Assert.Throws<InvalidOperationException>(() =>
            product.ReserveStock(warehouseId: 99, quantity: 10));
    }

    [Fact]
    public void ReserveStock_ShouldThrow_WhenProductInactive()
    {
        // Arrange
        var product = CreateValidProduct();
        product.ReceiveStock(warehouseId: 1, quantity: 100);
        // Stok varken Deactivate exception fırlattığından önce stoğu sıfırla
        product.IssueStock(warehouseId: 1, quantity: 100);
        product.Deactivate("Test deaktivasyon");

        // Act & Assert
        Assert.Throws<InvalidOperationException>(() =>
            product.ReserveStock(warehouseId: 1, quantity: 10));
    }

    [Fact]
    public void ReleaseReservation_ShouldDecreaseReservedQuantity()
    {
        // Arrange
        var product = CreateValidProduct();
        product.ReceiveStock(warehouseId: 1, quantity: 100);
        product.ReserveStock(warehouseId: 1, quantity: 40);
        var stockLevel = product.StockLevels.First();

        // Act
        product.ReleaseReservation(warehouseId: 1, quantity: 25);

        // Assert
        Assert.Equal(15, stockLevel.ReservedQuantity);
        Assert.Equal(100, stockLevel.Quantity);
        Assert.Equal(85, stockLevel.AvailableQuantity);
    }

    [Fact]
    public void ReleaseReservation_ShouldThrow_WhenExceedsReserved()
    {
        // Arrange
        var product = CreateValidProduct();
        product.ReceiveStock(warehouseId: 1, quantity: 100);
        product.ReserveStock(warehouseId: 1, quantity: 20);

        // Act & Assert
        Assert.Throws<InvalidOperationException>(() =>
            product.ReleaseReservation(warehouseId: 1, quantity: 30));
    }

    [Fact]
    public void IssueStock_ShouldConsumeReservation_WhenReservedSufficient()
    {
        // Arrange — fatura akışı: önce rezerve, sonra fatura kesimi
        var product = CreateValidProduct();
        product.ReceiveStock(warehouseId: 1, quantity: 100);
        product.ReserveStock(warehouseId: 1, quantity: 30);

        // Act — IssueStock rezerve miktarı tüketmeli, ek stoğa dokunmamalı
        product.IssueStock(warehouseId: 1, quantity: 30);

        // Assert
        var stockLevel = product.StockLevels.First();
        Assert.Equal(70, stockLevel.Quantity);
        Assert.Equal(0, stockLevel.ReservedQuantity);
        Assert.Equal(70, stockLevel.AvailableQuantity);
    }

    [Fact]
    public void IssueStock_ShouldMixReservedAndFreeStock_WhenPartialReservation()
    {
        // Arrange — 30 rezerve, 20'si rezerve dışı (toplam 50 talep)
        var product = CreateValidProduct();
        product.ReceiveStock(warehouseId: 1, quantity: 100);
        product.ReserveStock(warehouseId: 1, quantity: 30);

        // Act
        product.IssueStock(warehouseId: 1, quantity: 50);

        // Assert
        var stockLevel = product.StockLevels.First();
        Assert.Equal(50, stockLevel.Quantity);
        Assert.Equal(0, stockLevel.ReservedQuantity);
    }

    [Fact]
    public void IssueStock_ShouldUseFreeStockOnly_WhenNoReservation()
    {
        // Arrange
        var product = CreateValidProduct();
        product.ReceiveStock(warehouseId: 1, quantity: 100);

        // Act
        product.IssueStock(warehouseId: 1, quantity: 40);

        // Assert
        var stockLevel = product.StockLevels.First();
        Assert.Equal(60, stockLevel.Quantity);
        Assert.Equal(0, stockLevel.ReservedQuantity);
    }

    [Fact]
    public void AvailableQuantity_ShouldEqualQuantityMinusReserved()
    {
        // Arrange
        var product = CreateValidProduct();
        product.ReceiveStock(warehouseId: 1, quantity: 200);
        product.ReserveStock(warehouseId: 1, quantity: 75);

        // Assert
        var stockLevel = product.StockLevels.First();
        Assert.Equal(200 - 75, stockLevel.AvailableQuantity);
    }

    // ==================== IssueStock consumeReservation:false (rezervasyon koruma) ====================

    [Fact]
    public void IssueStock_NoConsumeReservation_ShouldNotTouchReservation_WhenAvailableSufficient()
    {
        // Arrange — 100 stok, 30 rezerve (70 kullanılabilir). Manuel çıkış 70'i geçmemeli.
        var product = CreateValidProduct();
        product.ReceiveStock(warehouseId: 1, quantity: 100);
        product.ReserveStock(warehouseId: 1, quantity: 30);

        // Act — rezervasyona dokunmadan yalnızca kullanılabilir stoktan düş
        product.IssueStock(warehouseId: 1, quantity: 70, consumeReservation: false);

        // Assert — ReservedQuantity korunur, başka siparişin rezervasyonu yenmez
        var stockLevel = product.StockLevels.First();
        Assert.Equal(30, stockLevel.Quantity);
        Assert.Equal(30, stockLevel.ReservedQuantity);
        Assert.Equal(0, stockLevel.AvailableQuantity);
    }

    [Fact]
    public void IssueStock_NoConsumeReservation_ShouldThrow_WhenExceedsAvailable()
    {
        // Arrange — 100 stok, 30 rezerve (70 kullanılabilir). 80 talep reddedilmeli.
        var product = CreateValidProduct();
        product.ReceiveStock(warehouseId: 1, quantity: 100);
        product.ReserveStock(warehouseId: 1, quantity: 30);

        // Act & Assert — kullanılabilirin üstü reddedilir; rezerveye inilmez
        Assert.Throws<InvalidOperationException>(() =>
            product.IssueStock(warehouseId: 1, quantity: 80, consumeReservation: false));

        // Stok ve rezervasyon değişmemiş olmalı
        var stockLevel = product.StockLevels.First();
        Assert.Equal(100, stockLevel.Quantity);
        Assert.Equal(30, stockLevel.ReservedQuantity);
    }

    [Fact]
    public void IssueStock_DefaultConsumeReservation_StillConsumesReservation()
    {
        // Arrange — varsayılan davranış (sipariş→fatura akışı) korunmalı (geriye uyumluluk)
        var product = CreateValidProduct();
        product.ReceiveStock(warehouseId: 1, quantity: 100);
        product.ReserveStock(warehouseId: 1, quantity: 30);

        // Act — bayrak verilmezse rezerve önce tüketilir (eski davranış)
        product.IssueStock(warehouseId: 1, quantity: 30);

        // Assert
        var stockLevel = product.StockLevels.First();
        Assert.Equal(70, stockLevel.Quantity);
        Assert.Equal(0, stockLevel.ReservedQuantity);
    }

    // ==================== STOCK COUNT (FON-14) ====================

    [Fact]
    public void RecordStockCount_BelowReserved_ShouldRecordAndKeepReservations()
    {
        // Arrange — 10 adet var, 8'i onaylı siparişlere ayrılmış; sayımda 5 çıkıyor.
        var product = CreateValidProduct();
        product.ReceiveStock(warehouseId: 1, quantity: 10);
        product.ReserveStock(warehouseId: 1, quantity: 8);
        product.ClearDomainEvents();

        // Act
        product.RecordStockCount(warehouseId: 1, countedQuantity: 5);

        // Assert — sayım kaydedildi, rezervasyon korundu, açık bildirildi.
        var stockLevel = product.StockLevels.Single();
        Assert.Equal(5, stockLevel.Quantity);
        Assert.Equal(8, stockLevel.ReservedQuantity);
        Assert.Equal(-3, stockLevel.AvailableQuantity);
        Assert.Equal(5, product.StockQuantity);
        var shortage = Assert.Single(product.DomainEvents.OfType<EstokDemo.Core.Domain.Events.StockCountShortageEvent>());
        Assert.Equal((1, 5, 8, 3), (shortage.WarehouseId, shortage.CountedQuantity, shortage.ReservedQuantity, shortage.Shortage));
    }

    [Theory]
    [InlineData(12, 12)] // fazla çıktı: giriş
    [InlineData(9, 9)]   // eksik ama rezerve (8) karşılanıyor
    [InlineData(10, 10)] // değişiklik yok
    public void RecordStockCount_WithoutShortage_ShouldNotRaiseShortage(int counted, int expected)
    {
        var product = CreateValidProduct();
        product.ReceiveStock(warehouseId: 1, quantity: 10);
        product.ReserveStock(warehouseId: 1, quantity: 8);
        product.ClearDomainEvents();

        product.RecordStockCount(warehouseId: 1, countedQuantity: counted);

        Assert.Equal(expected, product.StockLevels.Single().Quantity);
        Assert.Empty(product.DomainEvents.OfType<EstokDemo.Core.Domain.Events.StockCountShortageEvent>());
    }

    [Fact]
    public void RecordStockCount_Negative_ShouldThrow()
    {
        var product = CreateValidProduct();

        Assert.Throws<ArgumentException>(() => product.RecordStockCount(warehouseId: 1, countedQuantity: -1));
    }
}
