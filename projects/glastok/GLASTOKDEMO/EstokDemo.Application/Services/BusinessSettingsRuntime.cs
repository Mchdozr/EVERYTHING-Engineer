using EstokDemo.Application.DTOs;
using EstokDemo.Application.Validators;
using EstokDemo.Core;

namespace EstokDemo.Application.Services;

/// <summary>
/// ÜRN-04: işletme ayarlarını sürece uygular (saat dilimi, KDV seti, para birimi). API açılışta ve
/// ayar kaydında, arayüz girişten sonra çağırır. Her müşteri ayrı kurulum olduğundan süreç geneli
/// tek değer yeterlidir.
/// </summary>
public static class BusinessSettingsRuntime
{
    public static void Apply(BusinessSettingsDto settings)
    {
        TurkeyTime.UtcOffsetMinutes = settings.UtcOffsetMinutes;
        VatRates.Configure(settings.VatRates, settings.DefaultVatRate);
        CurrencyDisplay.Configure(settings.CurrencyCode, settings.CurrencySymbol);
    }
}
