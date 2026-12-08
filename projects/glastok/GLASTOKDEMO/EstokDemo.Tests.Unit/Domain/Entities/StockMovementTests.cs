using EstokDemo.Core.Entities;
using Xunit;

namespace EstokDemo.Tests.Unit.Domain.Entities;

public class StockMovementTests
{
    [Fact]
    public void StockMovement_ShouldInitialize_WithDefaultValues()
    {
        // Act
        var movement = new StockMovement();

        // Assert
        Assert.Equal(0, movement.Id);
        Assert.Equal(0, movement.ProductId);
        Assert.Equal(0, movement.WarehouseId);
        Assert.Null(movement.DestinationWarehouseId);
        Assert.Equal(0, movement.Quantity);
        Assert.Null(movement.UserId);
        Assert.Null(movement.Notes);
        Assert.True(movement.CreatedAt <= DateTime.UtcNow);
    }

    [Fact]
    public void Validate_ShouldThrow_WhenQuantityIsZero()
    {
        // Arrange
        var movement = new StockMovement
        {
            ProductId = 1,
            WarehouseId = 1,
            MovementType = MovementType.In,
            Quantity = 0
        };

        // Act & Assert
        var exception = Assert.Throws<InvalidOperationException>(() => movement.Validate());
        Assert.Contains("pozitif", exception.Message);
    }

    [Fact]
    public void Validate_ShouldThrow_WhenQuantityIsNegative()
    {
        // Arrange
        var movement = new StockMovement
        {
            ProductId = 1,
            WarehouseId = 1,
            MovementType = MovementType.In,
            Quantity = -10
        };

        // Act & Assert
        var exception = Assert.Throws<InvalidOperationException>(() => movement.Validate());
        Assert.Contains("pozitif", exception.Message);
    }

    [Fact]
    public void Validate_ShouldSucceed_ForValidInMovement()
    {
        // Arrange
        var movement = new StockMovement
        {
            ProductId = 1,
            WarehouseId = 1,
            MovementType = MovementType.In,
            Quantity = 100
        };

        // Act - should not throw
        movement.Validate();

        // Assert - if we get here, validation passed
        Assert.Equal(MovementType.In, movement.MovementType);
    }

    [Fact]
    public void Validate_ShouldThrow_WhenInMovementHasDestinationWarehouse()
    {
        // Arrange
        var movement = new StockMovement
        {
            ProductId = 1,
            WarehouseId = 1,
            DestinationWarehouseId = 2,
            MovementType = MovementType.In,
            Quantity = 100
        };

        // Act & Assert
        var exception = Assert.Throws<InvalidOperationException>(() => movement.Validate());
        Assert.Contains("hedef depo belirtilemez", exception.Message);
    }

    [Fact]
    public void Validate_ShouldSucceed_ForValidOutMovement()
    {
        // Arrange
        var movement = new StockMovement
        {
            ProductId = 1,
            WarehouseId = 1,
            MovementType = MovementType.Out,
            Quantity = 50
        };

        // Act - should not throw
        movement.Validate();

        // Assert
        Assert.Equal(MovementType.Out, movement.MovementType);
    }

    [Fact]
    public void Validate_ShouldThrow_WhenOutMovementHasDestinationWarehouse()
    {
        // Arrange
        var movement = new StockMovement
        {
            ProductId = 1,
            WarehouseId = 1,
            DestinationWarehouseId = 2,
            MovementType = MovementType.Out,
            Quantity = 50
        };

        // Act & Assert
        var exception = Assert.Throws<InvalidOperationException>(() => movement.Validate());
        Assert.Contains("hedef depo belirtilemez", exception.Message);
    }

    [Fact]
    public void Validate_ShouldSucceed_ForValidTransferMovement()
    {
        // Arrange
        var movement = new StockMovement
        {
            ProductId = 1,
            WarehouseId = 1,
            DestinationWarehouseId = 2,
            MovementType = MovementType.Transfer,
            Quantity = 25
        };

        // Act - should not throw
        movement.Validate();

        // Assert
        Assert.Equal(MovementType.Transfer, movement.MovementType);
    }

    [Fact]
    public void Validate_ShouldThrow_WhenTransferMissingDestinationWarehouse()
    {
        // Arrange
        var movement = new StockMovement
        {
            ProductId = 1,
            WarehouseId = 1,
            MovementType = MovementType.Transfer,
            Quantity = 25
        };

        // Act & Assert
        var exception = Assert.Throws<InvalidOperationException>(() => movement.Validate());
        Assert.Contains("hedef depo belirtilmelidir", exception.Message);
    }

    [Fact]
    public void Validate_ShouldThrow_WhenTransferSourceAndDestinationAreSame()
    {
        // Arrange
        var movement = new StockMovement
        {
            ProductId = 1,
            WarehouseId = 1,
            DestinationWarehouseId = 1, // Same as source
            MovementType = MovementType.Transfer,
            Quantity = 25
        };

        // Act & Assert
        var exception = Assert.Throws<InvalidOperationException>(() => movement.Validate());
        Assert.Contains("kaynak ve hedef depo aynı olamaz", exception.Message);
    }

    [Fact]
    public void Validate_ShouldSucceed_ForValidAdjustmentMovement()
    {
        // Arrange
        var movement = new StockMovement
        {
            ProductId = 1,
            WarehouseId = 1,
            MovementType = MovementType.Adjustment,
            Quantity = 10,
            QuantityDelta = -10,
            Notes = "Inventory count adjustment"
        };

        // Act - should not throw
        movement.Validate();

        // Assert
        Assert.Equal(MovementType.Adjustment, movement.MovementType);
    }

    [Fact]
    public void Validate_ShouldRejectAdjustmentDeltaWithWrongMagnitude()
    {
        var movement = new StockMovement
        {
            ProductId = 1,
            WarehouseId = 1,
            MovementType = MovementType.Adjustment,
            Quantity = 10,
            QuantityDelta = -9
        };

        Assert.Throws<InvalidOperationException>(() => movement.Validate());
    }

    [Fact]
    public void Validate_ShouldRejectQuantityDeltaForNonAdjustment()
    {
        var movement = new StockMovement
        {
            ProductId = 1,
            WarehouseId = 1,
            MovementType = MovementType.In,
            Quantity = 10,
            QuantityDelta = 10
        };

        Assert.Throws<InvalidOperationException>(() => movement.Validate());
    }

    [Fact]
    public void Validate_ShouldThrow_WhenAdjustmentHasDestinationWarehouse()
    {
        // Arrange
        var movement = new StockMovement
        {
            ProductId = 1,
            WarehouseId = 1,
            DestinationWarehouseId = 2,
            MovementType = MovementType.Adjustment,
            Quantity = 10
        };

        // Act & Assert
        var exception = Assert.Throws<InvalidOperationException>(() => movement.Validate());
        Assert.Contains("hedef depo belirtilemez", exception.Message);
    }

    [Fact]
    public void Validate_ShouldSucceed_ForValidReturnMovement()
    {
        // Arrange
        var movement = new StockMovement
        {
            ProductId = 1,
            WarehouseId = 1,
            MovementType = MovementType.Return,
            Quantity = 5,
            Notes = "Customer return"
        };

        // Act - should not throw
        movement.Validate();

        // Assert
        Assert.Equal(MovementType.Return, movement.MovementType);
    }

    [Fact]
    public void Validate_ShouldThrow_WhenReturnHasDestinationWarehouse()
    {
        // Arrange
        var movement = new StockMovement
        {
            ProductId = 1,
            WarehouseId = 1,
            DestinationWarehouseId = 2,
            MovementType = MovementType.Return,
            Quantity = 5
        };

        // Act & Assert
        var exception = Assert.Throws<InvalidOperationException>(() => movement.Validate());
        Assert.Contains("hedef depo belirtilemez", exception.Message);
    }

    [Theory]
    [InlineData(MovementType.In)]
    [InlineData(MovementType.Out)]
    [InlineData(MovementType.Adjustment)]
    [InlineData(MovementType.Return)]
    public void Validate_ShouldSucceed_ForAllSimpleMovementTypes(MovementType movementType)
    {
        // Arrange
        var movement = new StockMovement
        {
            ProductId = 1,
            WarehouseId = 1,
            MovementType = movementType,
            Quantity = 10
        };

        // Act & Assert - should not throw
        movement.Validate();
    }

    [Fact]
    public void MovementType_EnumValues_ShouldBeCorrect()
    {
        Assert.Equal(1, (int)MovementType.In);
        Assert.Equal(2, (int)MovementType.Out);
        Assert.Equal(3, (int)MovementType.Transfer);
        Assert.Equal(4, (int)MovementType.Adjustment);
        Assert.Equal(5, (int)MovementType.Return);
    }
}
