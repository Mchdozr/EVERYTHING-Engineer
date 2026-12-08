using EstokDemo.Application.DTOs;
using EstokDemo.Core;
using EstokDemo.Core.Entities;
using FluentValidation;

namespace EstokDemo.Application.Validators;

/// <summary>ÜRN-04: işletme ayarları kuralları.</summary>
public class BusinessSettingsDtoValidator : AbstractValidator<BusinessSettingsDto>
{
    private const string PrefixPattern = "^[A-Z0-9]{1,8}$";

    public BusinessSettingsDtoValidator()
    {
        RuleFor(x => x.InvoicePrefix)
            .NotEmpty().Matches(PrefixPattern).WithMessage("Fatura öneki 1-8 karakter olmalı; yalnızca büyük harf (A-Z) ve rakam.");
        RuleFor(x => x.OrderPrefix)
            .NotEmpty().Matches(PrefixPattern).WithMessage("Sipariş öneki 1-8 karakter olmalı; yalnızca büyük harf (A-Z) ve rakam.");
        RuleFor(x => x.OrderPrefix)
            .NotEqual(x => x.InvoicePrefix).WithMessage("Fatura ve sipariş önekleri farklı olmalı (sayaçlar öneke göre tutulur).");
        RuleFor(x => x.NumberDigits)
            .InclusiveBetween(3, 9).WithMessage("Sıra numarası 3 ile 9 hane arasında olmalı.");
        RuleFor(x => x)
            .Must(x => MaxLength(x) <= BusinessSettings.MaxDocumentNumberLength)
            .WithMessage($"Belge numarası en fazla {BusinessSettings.MaxDocumentNumberLength} karakter olabilir; öneki veya hane sayısını kısaltın.")
            .When(x => !string.IsNullOrEmpty(x.InvoicePrefix) && !string.IsNullOrEmpty(x.OrderPrefix));

        RuleFor(x => x.VatRates)
            .NotEmpty().WithMessage("En az bir KDV oranı girin.")
            .Must(rates => rates.Count <= 10).WithMessage("En fazla 10 KDV oranı tanımlanabilir.");
        RuleForEach(x => x.VatRates)
            .InclusiveBetween(0m, 100m).WithMessage("KDV oranı 0 ile 100 arasında olmalı.")
            .Must(rate => Quantities.HasAtMostDecimals(rate, 2)).WithMessage("KDV oranı en fazla 2 ondalık olabilir.");
        RuleFor(x => x.DefaultVatRate)
            .Must((dto, rate) => dto.VatRates.Contains(rate)).WithMessage("Varsayılan KDV oranı listede olmalı.");

        RuleFor(x => x.CurrencyCode)
            .Matches("^[A-Z]{3}$").WithMessage("Para birimi kodu 3 büyük harf olmalı (ör. TRY, EUR).");
        RuleFor(x => x.CurrencySymbol)
            .NotEmpty().MaximumLength(5).WithMessage("Para birimi sembolü 1-5 karakter olmalı.");

        RuleFor(x => x.UtcOffsetMinutes)
            .InclusiveBetween(-720, 840).WithMessage("UTC farkı -12:00 ile +14:00 arasında olmalı.")
            .Must(minutes => minutes % 15 == 0).WithMessage("UTC farkı 15 dakikanın katı olmalı.");
    }

    private static int MaxLength(BusinessSettingsDto dto) =>
        Math.Max(dto.InvoicePrefix.Length, dto.OrderPrefix.Length) + (dto.NumberIncludesYear ? 6 : 1) + dto.NumberDigits;
}

/// <summary>FON-18 / ÜRN-04: birim kuralları.</summary>
public class SaveUnitOfMeasureDtoValidator : AbstractValidator<SaveUnitOfMeasureDto>
{
    public SaveUnitOfMeasureDtoValidator()
    {
        RuleFor(x => x.Code).NotEmpty().Matches("^[A-Z0-9]{1,20}$")
            .WithMessage("Birim kodu 1-20 karakter olmalı; yalnızca büyük harf (A-Z) ve rakam.");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(50).WithMessage("Birim adı 1-50 karakter olmalı.");
        RuleFor(x => x.Symbol).NotEmpty().MaximumLength(20).WithMessage("Birim sembolü 1-20 karakter olmalı.");
        RuleFor(x => x.DecimalPlaces).InclusiveBetween(0, Quantities.MaxDecimals)
            .WithMessage($"Ondalık basamak 0 ile {Quantities.MaxDecimals} arasında olmalı.");
    }
}
