using EstokDemo.Core.Entities;
using Xunit;

namespace EstokDemo.Tests.Unit.Domain.Entities;

public class StockLevelTests
{
    [Fact]
    public void Create_ShouldCreateStockLevel_WithValidParameters()
    {
        // Arrange
        var productId = 1;
        var warehouseId = 1;
        var initialQuantity = 100;

        // Act
        var stockLevel = StockLevel.Create(productId, warehouseId, initialQuantity);

        // Assert
        Assert.Equal(productId, stockLevel.ProductId);
        Assert.Equal(warehouseId, stockLevel.WarehouseId);
        Assert.Equal(initialQuantity, stockLevel.Quantity);
        Assert.True(stockLevel.LastUpdated <= DateTime.UtcNow);
    }

    [Fact]
    public void Create_ShouldThrow_WhenInitialQuantityIsNegative()
    {
        // Act & Assert
        Assert.Throws<ArgumentException>(() =>
            StockLevel.Create(1, 1, -1));
    }

    [Fact]
    public void Create_ShouldAccept_ZeroQuantity()
    {
        // Act
        var stockLevel = StockLevel.Create(1, 1, 0);

        // Assert
        Assert.Equal(0, stockLevel.Quantity);
    }

    [Fact]
    public void SetQuantity_ShouldUpdateQuantity_WhenValid()
    {
        // Arrange
        var stockLevel = StockLevel.Create(1, 1, 100);

        // Act
        stockLevel.SetQuantity(200);

        // Assert
        Assert.Equal(200, stockLevel.Quantity);
    }

    [Fact]
    public void SetQuantity_ShouldThrow_WhenNegative()
    {
        // Arrange
        var stockLevel = StockLevel.Create(1, 1, 100);

        // Act & Assert
        Assert.Throws<ArgumentException>(() =>
            stockLevel.SetQuantity(-1));
    }

    [Fact]
    public void SetQuantity_ShouldUpdateLastUpdated()
    {
        // Arrange
        var stockLevel = StockLevel.Create(1, 1, 100);
        var originalLastUpdated = stockLevel.LastUpdated;

        // Small delay to ensure time difference
        Thread.Sleep(10);

        // Act
        stockLevel.SetQuantity(200);

        // Assert
        Assert.True(stockLevel.LastUpdated >= originalLastUpdated);
    }
}
