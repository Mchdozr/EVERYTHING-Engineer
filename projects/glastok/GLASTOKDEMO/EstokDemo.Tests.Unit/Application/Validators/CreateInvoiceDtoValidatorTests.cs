using EstokDemo.Application.DTOs;
using EstokDemo.Application.Validators;
using FluentValidation.TestHelper;
using Xunit;

namespace EstokDemo.Tests.Unit.Application.Validators;

public class CreateInvoiceDtoValidatorTests
{
    private readonly CreateInvoiceDtoValidator _validator = new();

    private static CreateInvoiceDto Valid() => new()
    {
        CustomerId = 1,
        WarehouseId = 1,
        Items = new List<CreateInvoiceItemDto>
        {
            new() { ProductId = 1, Quantity = 5, UnitPrice = 50m, VatRate = 20m, DiscountRate = 0m }
        }
    };

    [Fact]
    public void Valid_ShouldHaveNoErrors()
    {
        var result = _validator.TestValidate(Valid());
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void EmptyItems_HasError()
    {
        var dto = Valid();
        dto.Items.Clear();
        var result = _validator.TestValidate(dto);
        result.ShouldHaveValidationErrorFor(x => x.Items);
    }

    [Fact]
    public void TooManyItems_HasError()
    {
        var dto = Valid();
        dto.Items = Enumerable.Range(1, 1001)
            .Select(i => new CreateInvoiceItemDto { ProductId = i, Quantity = 1, UnitPrice = 1m })
            .ToList();
        var result = _validator.TestValidate(dto);
        result.ShouldHaveValidationErrorFor(x => x.Items);
    }

    [Fact]
    public void ZeroCustomerId_HasError()
    {
        var dto = Valid();
        dto.CustomerId = 0;
        var result = _validator.TestValidate(dto);
        result.ShouldHaveValidationErrorFor(x => x.CustomerId);
    }

    [Fact]
    public void NegativeWarehouseId_HasError()
    {
        var dto = Valid();
        dto.WarehouseId = -1;
        var result = _validator.TestValidate(dto);
        result.ShouldHaveValidationErrorFor(x => x.WarehouseId);
    }

    [Fact]
    public void DueDateBefore2000_HasError()
    {
        var dto = Valid();
        dto.DueDate = new DateTime(1999, 12, 31);
        var result = _validator.TestValidate(dto);
        result.ShouldHaveValidationErrorFor(x => x.DueDate);
    }

    [Fact]
    public void ItemQuantityZero_HasError()
    {
        var dto = Valid();
        dto.Items[0].Quantity = 0;
        var result = _validator.TestValidate(dto);
        result.ShouldHaveValidationErrorFor("Items[0].Quantity");
    }

    [Fact]
    public void ItemUnitPriceNegative_HasError()
    {
        var dto = Valid();
        dto.Items[0].UnitPrice = -1m;
        var result = _validator.TestValidate(dto);
        result.ShouldHaveValidationErrorFor("Items[0].UnitPrice");
    }

    [Fact]
    public void ItemUnitPriceTooHigh_HasError()
    {
        var dto = Valid();
        dto.Items[0].UnitPrice = 2_000_000_000m;
        var result = _validator.TestValidate(dto);
        result.ShouldHaveValidationErrorFor("Items[0].UnitPrice");
    }

    [Theory]
    [InlineData(25)]
    [InlineData(18)]
    [InlineData(8)]
    public void ItemVatRate_NotTurkishRate_HasError(int rate)
    {
        // FON-05: %25 / %8 / %18 kabul ediliyordu.
        var dto = Valid();
        dto.Items[0].VatRate = rate;
        var result = _validator.TestValidate(dto);
        result.ShouldHaveValidationErrorFor("Items[0].VatRate");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(10)]
    [InlineData(20)]
    public void ItemVatRate_TurkishRate_IsValid(int rate)
    {
        var dto = Valid();
        dto.Items[0].VatRate = rate;
        var result = _validator.TestValidate(dto);
        result.ShouldNotHaveValidationErrorFor("Items[0].VatRate");
    }

    [Fact]
    public void ItemVatRateOver100_HasError()
    {
        var dto = Valid();
        dto.Items[0].VatRate = 150m;
        var result = _validator.TestValidate(dto);
        result.ShouldHaveValidationErrorFor("Items[0].VatRate");
    }

    [Fact]
    public void ItemDiscountRateNegative_HasError()
    {
        var dto = Valid();
        dto.Items[0].DiscountRate = -5m;
        var result = _validator.TestValidate(dto);
        result.ShouldHaveValidationErrorFor("Items[0].DiscountRate");
    }
}
