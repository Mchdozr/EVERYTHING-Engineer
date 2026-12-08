using EstokDemo.Application.DTOs;
using FluentValidation;

namespace EstokDemo.Application.Validators;

/// <summary>
/// Türkiye'ye özgü vergi numarası kuralları:
/// - Bireysel (Type=1): TaxNumber 11 haneli TC kimlik no veya boş
/// - Kurumsal (Type=2): TaxNumber 10 haneli VKN ZORUNLU + TaxOffice ZORUNLU
/// Her iki durumda da format sayısal olmalı (regex tek başına yetmez,
/// kontrol algoritması yapılmıyor — uzunluk + numeric yeterli pragmatik kontrol).
/// </summary>
public class CreateCustomerDtoValidator : AbstractValidator<CreateCustomerDto>
{
    private const int IndividualTaxLength = 11;  // TC Kimlik
    private const int CorporateTaxLength = 10;   // VKN

    public CreateCustomerDtoValidator()
    {
        RuleFor(x => x.Type)
            .Must(t => t == 1 || t == 2)
            .WithMessage("Müşteri tipi 1 (Bireysel) veya 2 (Kurumsal) olmalıdır.");

        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Müşteri adı zorunludur.")
            .MaximumLength(200).WithMessage("Müşteri adı en fazla 200 karakter olabilir.");

        // Kurumsal müşteri kuralları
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

        // Bireysel müşteri: TaxNumber opsiyonel, ama girildiyse 11 haneli TC olmalı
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

    // null/empty: NotEmpty/Length kuralları zaten ilgileniyor — burada true dönerek
    // ek hata mesajı üretilmiyor (FluentValidation fail-fast değil, kümülatif).
    private static bool BeAllDigits(string? value) =>
        string.IsNullOrEmpty(value) || value.All(char.IsDigit);
}
