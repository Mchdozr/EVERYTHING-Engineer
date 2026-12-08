using EstokDemo.Core.Entities;

namespace EstokDemo.Core.Interfaces;

/// <summary>FON-18 / ÜRN-04: ölçü birimleri.</summary>
public interface IUnitOfMeasureRepository
{
    Task<IReadOnlyList<UnitOfMeasure>> GetAllAsync(bool includeInactive = false, CancellationToken cancellationToken = default);
    Task<UnitOfMeasure?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<bool> CodeExistsAsync(string code, int? excludeId = null, CancellationToken cancellationToken = default);
    /// <summary>Birim en az bir üründe kullanılıyor mu (pasif ürünler dahil).</summary>
    Task<bool> IsInUseAsync(int id, CancellationToken cancellationToken = default);
    void Add(UnitOfMeasure unit);
}
