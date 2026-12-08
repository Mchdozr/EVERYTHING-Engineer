using EstokDemo.Application.DTOs;
using EstokDemo.Application.Validators;
using EstokDemo.Core.Entities;
using Xunit;

namespace EstokDemo.Tests.Unit.Application.Validators;

/// <summary>
/// UI-21: sayımda fiili miktar 0 olabilir (rafta hiç kalmamış); diğer hareketlerde miktar en az 1.
/// Transfer hedef depo ister ve kaynaktan farklı olmalıdır.
/// </summary>
public sealed class StockCountValidationTests
{
    private readonly CreateStockMovementDtoValidator _validator = new();

    [Theory]
    [InlineData(MovementType.Adjustment, 0, true)]
    [InlineData(MovementType.Adjustment, 7, true)]
    [InlineData(MovementType.Adjustment, -1, false)]
    [InlineData(MovementType.In, 0, false)]
    [InlineData(MovementType.Out, 0, false)]
    [InlineData(MovementType.In, 1, true)]
    public void Quantity_ZeroIsAllowedOnlyForCount(MovementType type, int quantity, bool valid)
    {
        var result = _validator.Validate(new CreateStockMovementDto
        {
            ProductId = 1,
            WarehouseId = 1,
            MovementType = type,
            Quantity = quantity
        });

        Assert.Equal(valid, result.IsValid);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(1, false)]
    [InlineData(2, true)]
    public void Transfer_RequiresDifferentDestination(int? destination, bool valid)
    {
        var result = _validator.Validate(new CreateStockMovementDto
        {
            ProductId = 1,
            WarehouseId = 1,
            DestinationWarehouseId = destination,
            MovementType = MovementType.Transfer,
            Quantity = 3
        });

        Assert.Equal(valid, result.IsValid);
    }
}
