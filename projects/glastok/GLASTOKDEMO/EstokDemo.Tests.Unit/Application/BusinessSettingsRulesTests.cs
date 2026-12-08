using EstokDemo.Application.DTOs;
using EstokDemo.Application.Validators;
using EstokDemo.Core;
using EstokDemo.Core.Entities;
using Xunit;

namespace EstokDemo.Tests.Unit.Application;

/// <summary>ÜRN-04: numara biçimi, KDV listesi ve ayar doğrulama kuralları (süreç geneli değer değiştirmez).</summary>
public sealed class BusinessSettingsRulesTests
{
    private readonly BusinessSettingsDtoValidator _validator = new();

    [Fact]
    public void NumberFormat_WithAndWithoutYear()
    {
        var settings = new BusinessSettings();
        Assert.Equal("FTR-2026-00042", settings.FormatNumber("FTR", 2026, 42));

        settings.NumberIncludesYear = false;
        settings.NumberDigits = 7;
        Assert.Equal("LED-0000042", settings.FormatNumber("LED", 2026, 42));
        Assert.Equal("LED-", settings.NumberPrefix("LED", 2026));
    }

    [Fact]
    public void VatRates_RoundTrip_SortedAndDistinct()
    {
        var text = BusinessSettings.FormatVatRates([20m, 0m, 8.5m, 20m]);
        Assert.Equal("0;8.5;20", text);
        Assert.Equal([0m, 8.5m, 20m], new BusinessSettings { VatRates = text }.ParseVatRates());
    }

    [Fact]
    public void Defaults_AreValid() => Assert.True(_validator.Validate(new BusinessSettingsDto()).IsValid);

    [Theory]
    [InlineData("FTR", "FTR", 5, true, 180, "aynı önek")]
    [InlineData("ftr", "SIP", 5, true, 180, "küçük harf")]
    [InlineData("LEDAJANS", "SIP", 9, true, 180, "8 + 6 + 9 > 20 karakter")]
    [InlineData("FTR", "SIP", 2, true, 180, "hane < 3")]
    [InlineData("FTR", "SIP", 5, true, 190, "15 dakikanın katı değil")]
    [InlineData("FTR", "SIP", 5, true, 900, "+14:00'ten büyük")]
    public void Invalid_Settings_AreRejected(string invoicePrefix, string orderPrefix, int digits, bool year, int offset, string reason)
    {
        var result = _validator.Validate(new BusinessSettingsDto
        {
            InvoicePrefix = invoicePrefix,
            OrderPrefix = orderPrefix,
            NumberDigits = digits,
            NumberIncludesYear = year,
            UtcOffsetMinutes = offset
        });
        Assert.False(result.IsValid, reason);
    }

    [Fact]
    public void DefaultVat_MustBeInList_AndRatesWithinRange()
    {
        Assert.False(_validator.Validate(new BusinessSettingsDto { VatRates = [0m, 10m], DefaultVatRate = 20m }).IsValid);
        Assert.False(_validator.Validate(new BusinessSettingsDto { VatRates = [0m, 120m], DefaultVatRate = 0m }).IsValid);
        Assert.True(_validator.Validate(new BusinessSettingsDto { VatRates = [0m, 8.5m, 20m], DefaultVatRate = 8.5m }).IsValid);
    }

    [Theory]
    [InlineData(180, "UTC+03:00")]
    [InlineData(-330, "UTC-05:30")]
    [InlineData(0, "UTC+00:00")]
    public void Offset_Label(int minutes, string expected) => Assert.Equal(expected, TurkeyTime.FormatOffset(minutes));

    [Fact]
    public void Normalize_DropsTrailingZeros_ForSelectBinding()
    {
        Assert.Equal("20", Quantities.Normalize(20.00m).ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal("8.5", Quantities.Normalize(8.50m).ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(20m, BusinessSettingsServiceToDto(20.00m));
    }

    private static decimal BusinessSettingsServiceToDto(decimal stored) =>
        EstokDemo.Application.Services.BusinessSettingsService.ToDto(new BusinessSettings { DefaultVatRate = stored }).DefaultVatRate;
}
