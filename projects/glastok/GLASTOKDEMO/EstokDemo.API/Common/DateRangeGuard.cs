namespace EstokDemo.API.Common;

/// <summary>
/// DateTime query parametreleri için makul sınır kontrolü.
/// SQL Server datetime2 type ile uyumlu (0001-9999) ama uygulama mantığı için
/// 2000-2099 daha sıkı tutuldu — DateTime.MinValue veya 9999 gibi değerler
/// EF Core / sorgu performansı için zararlı.
/// </summary>
public static class DateRangeGuard
{
    public static readonly DateTime MinAllowed = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    public static readonly DateTime MaxAllowed = new(2099, 12, 31, 23, 59, 59, DateTimeKind.Utc);

    public static bool IsValid(DateTime? date)
    {
        if (!date.HasValue) return true;
        return date.Value >= MinAllowed && date.Value <= MaxAllowed;
    }

    /// <summary>
    /// Returns null if both bounds are valid; otherwise a user-readable error message.
    /// </summary>
    public static string? Validate(DateTime? startDate, DateTime? endDate)
    {
        if (!IsValid(startDate))
            return "Başlangıç tarihi 2000-2099 aralığında olmalıdır.";
        if (!IsValid(endDate))
            return "Bitiş tarihi 2000-2099 aralığında olmalıdır.";
        if (startDate.HasValue && endDate.HasValue && startDate.Value > endDate.Value)
            return "Başlangıç tarihi bitiş tarihinden büyük olamaz.";
        return null;
    }

    public static string? ValidateMaximumSpan(DateTime startDate, DateTime endDate, int maximumDays)
    {
        if ((endDate.Date - startDate.Date).TotalDays <= maximumDays)
            return null;

        return $"Tarih aralığı en fazla {maximumDays} gün olabilir.";
    }
}
