using EstokDemo.Application.DTOs;
using FluentValidation;

namespace EstokDemo.Application.Validators;

public class UpdateWarehouseDtoValidator : AbstractValidator<UpdateWarehouseDto>
{
    public UpdateWarehouseDtoValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Depo adı gereklidir.")
            .MaximumLength(200).WithMessage("Depo adı en fazla 200 karakter olabilir.");

        RuleFor(x => x.Code)
            .NotEmpty().WithMessage("Depo kodu gereklidir.")
            .MaximumLength(50).WithMessage("Depo kodu en fazla 50 karakter olabilir.");
    }
}
