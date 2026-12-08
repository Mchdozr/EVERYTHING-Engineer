using EstokDemo.Application.DTOs;
using FluentValidation;

namespace EstokDemo.Application.Validators;

public class UpdateStockMovementDtoValidator : AbstractValidator<UpdateStockMovementDto>
{
    public UpdateStockMovementDtoValidator()
    {
        RuleFor(x => x.Notes)
            .MaximumLength(1000)
            .WithMessage("Notlar en fazla 1000 karakter olabilir.");
    }
}
