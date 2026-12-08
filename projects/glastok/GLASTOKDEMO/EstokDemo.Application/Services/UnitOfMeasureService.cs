using EstokDemo.Application.DTOs;
using EstokDemo.Core.Entities;
using EstokDemo.Core.Exceptions;
using EstokDemo.Core.Interfaces;
using FluentValidation;
using ValidationException = EstokDemo.Core.Exceptions.ValidationException;

namespace EstokDemo.Application.Services;

public interface IUnitOfMeasureService
{
    Task<UnitOfMeasureDto> CreateAsync(SaveUnitOfMeasureDto dto, CancellationToken cancellationToken = default);
    Task<UnitOfMeasureDto> UpdateAsync(int id, SaveUnitOfMeasureDto dto, CancellationToken cancellationToken = default);
}

/// <summary>
/// ÜRN-04: birim yönetimi. Kod benzersizdir; kullanımdaki birimin ondalık sayısı azaltılamaz (mevcut
/// stok ve belge miktarları geçersiz kalırdı); varsayılan birim (Adet) pasifleştirilemez. Pasif birim
/// mevcut ürünlerde kalır, yeni ürüne seçilemez.
/// </summary>
public class UnitOfMeasureService : IUnitOfMeasureService
{
    private readonly IUnitOfMeasureRepository _units;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IValidator<SaveUnitOfMeasureDto> _validator;

    public UnitOfMeasureService(IUnitOfMeasureRepository units, IUnitOfWork unitOfWork, IValidator<SaveUnitOfMeasureDto> validator)
    {
        _units = units;
        _unitOfWork = unitOfWork;
        _validator = validator;
    }

    public async Task<UnitOfMeasureDto> CreateAsync(SaveUnitOfMeasureDto dto, CancellationToken cancellationToken = default)
    {
        await ValidateAsync(dto, null, cancellationToken);
        var unit = new UnitOfMeasure
        {
            Code = dto.Code,
            Name = dto.Name,
            Symbol = dto.Symbol,
            DecimalPlaces = dto.DecimalPlaces,
            IsActive = dto.IsActive
        };
        _units.Add(unit);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ToDto(unit);
    }

    public async Task<UnitOfMeasureDto> UpdateAsync(int id, SaveUnitOfMeasureDto dto, CancellationToken cancellationToken = default)
    {
        var unit = await _units.GetByIdAsync(id, cancellationToken) ?? throw new NotFoundException("Birim", id);
        await ValidateAsync(dto, id, cancellationToken);

        if (id == UnitOfMeasure.DefaultId && !dto.IsActive)
            throw new ValidationException("Varsayılan birim (Adet) pasifleştirilemez.");
        if (dto.DecimalPlaces < unit.DecimalPlaces && await _units.IsInUseAsync(id, cancellationToken))
            throw new ValidationException(
                $"'{unit.Name}' birimi ürünlerde kullanılıyor; ondalık basamak sayısı azaltılamaz (mevcut miktarlar geçersiz kalır).");

        unit.Code = dto.Code;
        unit.Name = dto.Name;
        unit.Symbol = dto.Symbol;
        unit.DecimalPlaces = dto.DecimalPlaces;
        unit.IsActive = dto.IsActive;
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ToDto(unit);
    }

    private async Task ValidateAsync(SaveUnitOfMeasureDto dto, int? id, CancellationToken cancellationToken)
    {
        dto.Code = (dto.Code ?? string.Empty).Trim().ToUpperInvariant();
        dto.Name = (dto.Name ?? string.Empty).Trim();
        dto.Symbol = (dto.Symbol ?? string.Empty).Trim();
        var validation = await _validator.ValidateAsync(dto, cancellationToken);
        if (!validation.IsValid)
            throw new ValidationException(string.Join(" ", validation.Errors.Select(e => e.ErrorMessage).Distinct()));
        if (await _units.CodeExistsAsync(dto.Code, id, cancellationToken))
            throw new ValidationException($"'{dto.Code}' kodlu birim zaten var.");
    }

    public static UnitOfMeasureDto ToDto(UnitOfMeasure unit) => new()
    {
        Id = unit.Id,
        Code = unit.Code,
        Name = unit.Name,
        Symbol = unit.Symbol,
        DecimalPlaces = unit.DecimalPlaces,
        IsActive = unit.IsActive
    };
}
