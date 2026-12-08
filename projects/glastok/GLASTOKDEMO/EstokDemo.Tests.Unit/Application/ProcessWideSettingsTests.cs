using EstokDemo.Application.DTOs;
using EstokDemo.Application.Services;
using EstokDemo.Application.Validators;
using EstokDemo.Core;
using Xunit;

namespace EstokDemo.Tests.Unit.Application;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ProcessWideSettingsCollection
{
    public const string Name = "Süreç geneli işletme ayarları";
}

/// <summary>
/// ÜRN-04: KDV seti, saat dilimi ve para birimi süreç geneli değerlerdir. Bu testler onları değiştirdiği
/// için paralel olmayan koleksiyonda çalışır ve sonunda Türkiye varsayılanlarını geri yükler.
/// </summary>
[Collection(ProcessWideSettingsCollection.Name)]
public sealed class ProcessWideSettingsTests
{
    [Fact]
    public void Apply_ChangesVatSet_TimeZone_AndCurrency_ThenDefaultsRestore()
    {
        try
        {
            BusinessSettingsRuntime.Apply(new BusinessSettingsDto
            {
                VatRates = [0m, 8.5m, 20m],
                DefaultVatRate = 8.5m,
                UtcOffsetMinutes = 60,
                CurrencyCode = "EUR",
                CurrencySymbol = "€"
            });

            Assert.True(VatRates.IsAllowed(8.5m));
            Assert.False(VatRates.IsAllowed(10m));
            Assert.Equal(8.5m, VatRates.Default);
            Assert.Equal("KDV oranı %0, %8.5 veya %20 olmalıdır.", VatRates.Message);
            Assert.Equal("€", CurrencyDisplay.Symbol);

            // UTC+1: 31.12.2026 23:30 UTC → 01.01.2027 00:30 yerel; gün aralığı yerel gece yarısından.
            Assert.Equal("01.01.2027", TurkeyTime.FormatTurkeyDate(new DateTime(2026, 12, 31, 23, 30, 0, DateTimeKind.Utc)));
            var (from, to) = TurkeyTime.DayRangeToUtc(new DateTime(2027, 1, 1), new DateTime(2027, 1, 1));
            Assert.Equal((new DateTime(2026, 12, 31, 23, 0, 0), new DateTime(2027, 1, 1, 23, 0, 0)), (from, to));
        }
        finally
        {
            BusinessSettingsRuntime.Apply(new BusinessSettingsDto());
        }

        Assert.Equal(TurkeyTime.DefaultUtcOffsetMinutes, TurkeyTime.UtcOffsetMinutes);
        Assert.Equal("KDV oranı %0, %1, %10 veya %20 olmalıdır.", VatRates.Message);
        Assert.Equal("₺", CurrencyDisplay.Symbol);
    }
}
