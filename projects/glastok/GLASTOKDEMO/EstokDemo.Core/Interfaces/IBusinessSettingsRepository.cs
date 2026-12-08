using EstokDemo.Core.Entities;

namespace EstokDemo.Core.Interfaces;

/// <summary>ÜRN-04: işletme ayarları (tek satır).</summary>
public interface IBusinessSettingsRepository
{
    /// <summary>Ayar satırı (izlenen); yoksa varsayılanlarla oluşturulur.</summary>
    Task<BusinessSettings> GetAsync(CancellationToken cancellationToken = default);
}
