using EstokDemo.Core.Entities;
using Xunit;

namespace EstokDemo.Tests.Unit.Domain.Entities;

public class WarehouseTests
{
    [Fact]
    public void Warehouse_ShouldInitialize_WithDefaultValues()
    {
        // Act
        var warehouse = new Warehouse();

        // Assert
        Assert.Equal(0, warehouse.Id);
        Assert.Equal(string.Empty, warehouse.Name);
        Assert.Equal(string.Empty, warehouse.Code);
        Assert.Null(warehouse.Address);
        Assert.True(warehouse.IsActive);
        Assert.True(warehouse.CreatedAt <= DateTime.UtcNow);
        Assert.Empty(warehouse.StockMovements);
        Assert.Empty(warehouse.StockLevels);
    }

    [Fact]
    public void Warehouse_ShouldSetProperties_Correctly()
    {
        // Arrange & Act
        var warehouse = new Warehouse
        {
            Id = 1,
            Name = "Main Warehouse",
            Code = "WH-001",
            Address = "123 Storage St.",
            IsActive = true
        };

        // Assert
        Assert.Equal(1, warehouse.Id);
        Assert.Equal("Main Warehouse", warehouse.Name);
        Assert.Equal("WH-001", warehouse.Code);
        Assert.Equal("123 Storage St.", warehouse.Address);
        Assert.True(warehouse.IsActive);
    }

    [Fact]
    public void Warehouse_ShouldAllowNullAddress()
    {
        // Arrange & Act
        var warehouse = new Warehouse
        {
            Id = 1,
            Name = "Test Warehouse",
            Code = "WH-TEST",
            Address = null
        };

        // Assert
        Assert.Null(warehouse.Address);
    }

    [Fact]
    public void Warehouse_ShouldBeDeactivated()
    {
        // Arrange
        var warehouse = new Warehouse
        {
            Id = 1,
            Name = "Test Warehouse",
            Code = "WH-TEST",
            IsActive = true
        };

        // Act
        warehouse.IsActive = false;

        // Assert
        Assert.False(warehouse.IsActive);
    }

    [Fact]
    public void Warehouse_StockMovements_ShouldBeEmptyByDefault()
    {
        // Arrange & Act
        var warehouse = new Warehouse();

        // Assert
        Assert.NotNull(warehouse.StockMovements);
        Assert.Empty(warehouse.StockMovements);
    }

    [Fact]
    public void Warehouse_StockLevels_ShouldBeEmptyByDefault()
    {
        // Arrange & Act
        var warehouse = new Warehouse();

        // Assert
        Assert.NotNull(warehouse.StockLevels);
        Assert.Empty(warehouse.StockLevels);
    }
}
