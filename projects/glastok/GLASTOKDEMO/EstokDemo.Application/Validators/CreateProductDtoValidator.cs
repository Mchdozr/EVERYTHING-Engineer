using EstokDemo.Application.DTOs;
using FluentValidation;

namespace EstokDemo.Application.Validators;

public class CreateProductDtoValidator : AbstractValidator<CreateProductDto>
{
    public CreateProductDtoValidator()
    {
        RuleFor(x => x.Code)
            .NotEmpty().WithMessage("Ürün kodu gereklidir.")
            .MaximumLength(50).WithMessage("Ürün kodu en fazla 50 karakter olabilir.");

        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Ürün adı gereklidir.")
            .MaximumLength(200).WithMessage("Ürün adı en fazla 200 karakter olabilir.");

        RuleFor(x => x.CategoryId)
            .GreaterThan(0).WithMessage("Geçerli bir kategori seçilmelidir.");

        RuleFor(x => x.UnitPrice)
            .GreaterThanOrEqualTo(0).WithMessage("Birim fiyat 0'dan küçük olamaz.")
            .LessThanOrEqualTo(999999999.99m).WithMessage("Birim fiyat en fazla 999.999.999,99 olabilir.");

        RuleFor(x => x.MinStockLevel)
            .GreaterThanOrEqualTo(0).WithMessage("Minimum stok seviyesi 0'dan küçük olamaz.");
    }
}

