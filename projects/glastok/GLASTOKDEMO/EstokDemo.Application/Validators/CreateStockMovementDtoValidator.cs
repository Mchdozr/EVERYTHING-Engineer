using EstokDemo.Application.DTOs;
using EstokDemo.Core.Entities;
using FluentValidation;

namespace EstokDemo.Application.Validators;

public class CreateStockMovementDtoValidator : AbstractValidator<CreateStockMovementDto>
{
    public CreateStockMovementDtoValidator()
    {
        RuleFor(x => x.ProductId)
            .GreaterThan(0).WithMessage("Geçerli bir ürün seçilmelidir.");

        RuleFor(x => x.WarehouseId)
            .GreaterThan(0).WithMessage("Geçerli bir depo seçilmelidir.");

        RuleFor(x => x.Quantity)
            .GreaterThan(0).WithMessage("Miktar 0'dan büyük olmalıdır.")
            .When(x => x.MovementType != MovementType.Adjustment);

        // UI-21: sayımda fiili miktar 0 olabilir (rafta hiç kalmamış).
        RuleFor(x => x.Quantity)
            .GreaterThanOrEqualTo(0).WithMessage("Sayılan miktar negatif olamaz.")
            .When(x => x.MovementType == MovementType.Adjustment);

        RuleFor(x => x.MovementType)
            .IsInEnum().WithMessage("Geçerli bir hareket tipi seçilmelidir.");

        // Transfer işlemi için hedef depo zorunlu ve kaynak depodan farklı olmalı
        RuleFor(x => x.DestinationWarehouseId)
            .NotNull()
            .WithMessage("Transfer işleminde hedef depo (DestinationWarehouseId) belirtilmelidir.")
            .When(x => x.MovementType == MovementType.Transfer);

        RuleFor(x => x.DestinationWarehouseId)
            .NotEqual(x => x.WarehouseId)
            .WithMessage("Transfer işleminde kaynak ve hedef depo aynı olamaz.")
            .When(x => x.MovementType == MovementType.Transfer && x.DestinationWarehouseId.HasValue);

        // Non-transfer işlemlerinde hedef depo olmamalı
        RuleFor(x => x.DestinationWarehouseId)
            .Null()
            .WithMessage("Bu işlem tipinde hedef depo belirtilemez.")
            .When(x => x.MovementType != MovementType.Transfer);
    }
}

