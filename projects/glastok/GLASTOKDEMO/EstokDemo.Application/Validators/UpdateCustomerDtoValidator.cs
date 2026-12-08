using EstokDemo.Application.DTOs;
using FluentValidation;

namespace EstokDemo.Application.Validators;

/// <summary>
/// Update kuralları Create ile aynı. UpdateCustomerDto'nun ek IsActive alanı için
/// validation gereksiz (bool, default true).
/// </summary>
public class UpdateCustomerDtoValidator : AbstractValidator<UpdateCustomerDto>
{
    private const int IndividualTaxLength = 11;
    private const int CorporateTaxLength = 10;

    public UpdateCustomerDtoValidator()
    {
        RuleFor(x => x.Type)
            .Must(t => t == 1 || t == 2)
            .WithMessage("Müşteri tipi 1 (Bireysel) veya 2 (Kurumsal) olmalıdır.");

        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Müşteri adı zorunludur.")
            .MaximumLength(200);

        When(x => x.Type == 2, () =>
        {
            RuleFor(x => x.CompanyName)
                .NotEmpty().WithMessage("Kurumsal müşteri için firma adı zorunludur.")
                .MaximumLength(300);

            RuleFor(x => x.TaxNumber)
                .NotEmpty().WithMessage("Kurumsal müşteri için vergi numarası (VKN) zorunludur.")
                .Length(CorporateTaxLength).WithMessage($"VKN {CorporateTaxLength} haneli olmalıdır.")
                .Must(BeAllDigits).WithMessage("VKN yalnızca rakam içermelidir.");

            RuleFor(x => x.TaxOffice)
                .NotEmpty().WithMessage("Kurumsal müşteri için vergi dairesi zorunludur.")
                .MaximumLength(100);
        });

        When(x => x.Type == 1 && !string.IsNullOrEmpty(x.TaxNumber), () =>
        {
            RuleFor(x => x.TaxNumber)
                .Length(IndividualTaxLength).WithMessage($"Bireysel müşteri için TC Kimlik No {IndividualTaxLength} haneli olmalıdır.")
                .Must(BeAllDigits).WithMessage("TC Kimlik No yalnızca rakam içermelidir.");
        });

        RuleFor(x => x.Email)
            .EmailAddress().When(x => !string.IsNullOrEmpty(x.Email))
            .WithMessage("Geçerli bir e-posta adresi giriniz.")
            .MaximumLength(200);

        RuleFor(x => x.Phone).MaximumLength(20);
        RuleFor(x => x.Address).MaximumLength(500);
        RuleFor(x => x.City).MaximumLength(100);
        RuleFor(x => x.District).MaximumLength(100);
        RuleFor(x => x.PostalCode).MaximumLength(10);
        RuleFor(x => x.Notes).MaximumLength(1000);
    }

    private static bool BeAllDigits(string? value) =>
        string.IsNullOrEmpty(value) || value.All(char.IsDigit);
}
