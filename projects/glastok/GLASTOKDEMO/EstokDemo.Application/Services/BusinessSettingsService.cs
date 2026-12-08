using EstokDemo.Application.DTOs;
using EstokDemo.Core;
using EstokDemo.Core.Entities;
using EstokDemo.Core.Interfaces;
using FluentValidation;

namespace EstokDemo.Application.Services;

public interface IBusinessSettingsService
{
    Task<BusinessSettingsDto> GetAsync(CancellationToken cancellationToken = default);
    Task<BusinessSettingsDto> UpdateAsync(BusinessSettingsDto dto, CancellationToken cancellationToken = default);
}

/// <summary>ÜRN-04: işletme ayarları; kayıttan sonra sürece uygulanır.</summary>
public class BusinessSettingsService : IBusinessSettingsService
{
    private readonly IBusinessSettingsRepository _repository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IValidator<BusinessSettingsDto> _validator;

    public BusinessSettingsService(
        IBusinessSettingsRepository repository,
        IUnitOfWork unitOfWork,
        IValidator<BusinessSettingsDto> validator)
    {
        _repository = repository;
        _unitOfWork = unitOfWork;
        _validator = validator;
    }

    public async Task<BusinessSettingsDto> GetAsync(CancellationToken cancellationToken = default) =>
        ToDto(await _repository.GetAsync(cancellationToken));

    public async Task<BusinessSettingsDto> UpdateAsync(BusinessSettingsDto dto, CancellationToken cancellationToken = default)
    {
        dto.InvoicePrefix = (dto.InvoicePrefix ?? string.Empty).Trim().ToUpperInvariant();
        dto.OrderPrefix = (dto.OrderPrefix ?? string.Empty).Trim().ToUpperInvariant();
        dto.CurrencyCode = (dto.CurrencyCode ?? string.Empty).Trim().ToUpperInvariant();
        dto.CurrencySymbol = (dto.CurrencySymbol ?? string.Empty).Trim();
        dto.VatRates = (dto.VatRates ?? []).Distinct().Order().ToList();

        var validation = await _validator.ValidateAsync(dto, cancellationToken);
        if (!validation.IsValid)
            throw new Core.Exceptions.ValidationException(string.Join(" ", validation.Errors.Select(e => e.ErrorMessage).Distinct()));

        var settings = await _repository.GetAsync(cancellationToken);
        settings.InvoicePrefix = dto.InvoicePrefix;
        settings.OrderPrefix = dto.OrderPrefix;
        settings.NumberIncludesYear = dto.NumberIncludesYear;
        settings.NumberDigits = dto.NumberDigits;
        settings.VatRates = BusinessSettings.FormatVatRates(dto.VatRates);
        settings.DefaultVatRate = dto.DefaultVatRate;
        settings.CurrencyCode = dto.CurrencyCode;
        settings.CurrencySymbol = dto.CurrencySymbol;
        settings.UtcOffsetMinutes = dto.UtcOffsetMinutes;
        settings.UpdatedAt = DateTime.UtcNow;
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var result = ToDto(settings);
        BusinessSettingsRuntime.Apply(result);
        return result;
    }

    public static BusinessSettingsDto ToDto(BusinessSettings settings)
    {
        var year = TurkeyTime.TodayForReports.Year;
        return new BusinessSettingsDto
        {
            InvoicePrefix = settings.InvoicePrefix,
            OrderPrefix = settings.OrderPrefix,
            NumberIncludesYear = settings.NumberIncludesYear,
            NumberDigits = settings.NumberDigits,
            VatRates = settings.ParseVatRates().ToList(),
            DefaultVatRate = Quantities.Normalize(settings.DefaultVatRate),
            CurrencyCode = settings.CurrencyCode,
            CurrencySymbol = settings.CurrencySymbol,
            UtcOffsetMinutes = settings.UtcOffsetMinutes,
            InvoiceNumberExample = settings.FormatNumber(settings.InvoicePrefix, year, 1),
            OrderNumberExample = settings.FormatNumber(settings.OrderPrefix, year, 1),
            UpdatedAt = settings.UpdatedAt
        };
    }
}
