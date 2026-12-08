using EstokDemo.Application.Services;
using EstokDemo.Shared.Services;

namespace EstokDemo.Blazor.Services;

/// <summary>
/// ÜRN-04: arayüz sürecine işletme ayarlarını (saat dilimi, KDV seti, para birimi) uygular. Ayarlar
/// API'den kullanıcı adına okunur; tek kiracılı kurulumda süreç geneli değerler yeterlidir. Ayar
/// ekranı kaydedince <see cref="MarkApplied"/> ile güncellenir; diğer süreçlerdeki değişiklikler için
/// 5 dakikada bir tazelenir.
/// </summary>
public sealed class BusinessSettingsLoader
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(5);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private DateTime _appliedAt = DateTime.MinValue;

    public async Task EnsureAppliedAsync(ApiService api)
    {
        if (DateTime.UtcNow - _appliedAt < RefreshInterval)
            return;

        await _gate.WaitAsync();
        try
        {
            if (DateTime.UtcNow - _appliedAt < RefreshInterval)
                return;
            BusinessSettingsRuntime.Apply(await api.GetBusinessSettingsAsync());
            _appliedAt = DateTime.UtcNow;
        }
        catch
        {
            // Ayar okunamazsa varsayılanlar (Türkiye) geçerli kalır; bir sonraki sayfada yeniden denenir.
        }
        finally
        {
            _gate.Release();
        }
    }

    public void MarkApplied(EstokDemo.Application.DTOs.BusinessSettingsDto settings)
    {
        BusinessSettingsRuntime.Apply(settings);
        _appliedAt = DateTime.UtcNow;
    }
}
