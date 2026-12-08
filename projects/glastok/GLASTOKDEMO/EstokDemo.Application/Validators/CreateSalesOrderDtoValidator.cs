using EstokDemo.Application.DTOs;
using FluentValidation;

namespace EstokDemo.Application.Validators;

public class CreateSalesOrderDtoValidator : AbstractValidator<CreateSalesOrderDto>
{
    private const int MaxItemCount = 1000;

    public CreateSalesOrderDtoValidator()
    {
        RuleFor(x => x.CustomerId)
            .GreaterThan(0).WithMessage("Geçerli bir müşteri seçilmelidir.");

        RuleFor(x => x.WarehouseId)
            .GreaterThan(0).When(x => x.WarehouseId.HasValue)
            .WithMessage("Geçerli bir depo seçilmelidir.");

        RuleFor(x => x.Notes).MaximumLength(1000);

        RuleFor(x => x.Items)
            .NotEmpty().WithMessage("En az bir kalem eklemelisiniz.")
            .Must(items => items.Count <= MaxItemCount)
            .WithMessage($"Bir siparişte en fazla {MaxItemCount} kalem olabilir.");

        RuleForEach(x => x.Items).SetValidator(new CreateSalesOrderItemDtoValidator());
    }
}

public class CreateSalesOrderItemDtoValidator : AbstractValidator<CreateSalesOrderItemDto>
{
    private const decimal MaxUnitPrice = 1_000_000_000m;

    public CreateSalesOrderItemDtoValidator()
    {
        RuleFor(x => x.ProductId)
            .GreaterThan(0).WithMessage("Geçerli bir ürün seçilmelidir.");

        RuleFor(x => x.Quantity)
            .GreaterThan(0).WithMessage("Miktar 0'dan büyük olmalıdır.");

        RuleFor(x => x.UnitPrice)
            .GreaterThanOrEqualTo(0).WithMessage("Birim fiyat negatif olamaz.")
            .LessThanOrEqualTo(MaxUnitPrice).WithMessage($"Birim fiyat {MaxUnitPrice:N0} TL'yi geçemez.");

        RuleFor(x => x.VatRate)
            .Must(VatRates.IsAllowed).WithMessage(_ => VatRates.Message);

        RuleFor(x => x.DiscountRate)
            .InclusiveBetween(0, 100).WithMessage("İskonto oranı 0-100 arasında olmalıdır.");
    }
}
