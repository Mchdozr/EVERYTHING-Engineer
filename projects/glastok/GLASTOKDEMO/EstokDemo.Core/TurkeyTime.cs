using System.Globalization;

namespace EstokDemo.Core;

/// <summary>
/// İşletme saatine (varsayılan Türkiye) çeviriler. Veritabanındaki UTC anları değiştirmez;
/// yalnızca gösterim / metin üretimi ve gün kovaları için kullanılır.
/// </summary>
public static class TurkeyTime
{
    // ÜRN-04: işletme saat dilimi, UTC farkı (dakika). Varsayılan Türkiye (+03:00; 2016'dan beri yaz
    // saati yok). İşletme ayarlarından yüklenir. Sabit fark kullanılır: gün kovasını veritabanında
    // hesaplayan sorgular (raporlar) saat dilimi verisine erişemez. Ad tarihsel olarak korunuyor.
    public const int DefaultUtcOffsetMinutes = 180;
    private static int _utcOffsetMinutes = DefaultUtcOffsetMinutes;

    public static int UtcOffsetMinutes
    {
        get => Volatile.Read(ref _utcOffsetMinutes);
        set => Volatile.Write(ref _utcOffsetMinutes, value);
    }

    /// <summary>EF/SQL'den gelen Unspecified değerler bu projede UTC kabul edilir.</summary>
    public static DateTime AssumeUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };

    public static DateTime UtcToTurkey(DateTime utc) =>
        DateTime.SpecifyKind(AssumeUtc(utc).AddMinutes(UtcOffsetMinutes), DateTimeKind.Unspecified);

    public static DateTime TurkeyNow => UtcToTurkey(DateTime.UtcNow);

    /// <summary>Bugünün işletme takvim günü (rapor varsayılanları, belge numarası yılı).</summary>
    public static DateTime TodayForReports => TurkeyNow.Date;

    /// <summary>
    /// [ilk gün 00:00, son gün ertesi 00:00) yerel aralığının UTC karşılığı. Girdilerin yalnızca
    /// tarih kısmı kullanılır (kullanıcının seçtiği takvim günleri).
    /// </summary>
    public static (DateTime FromUtc, DateTime ToUtcExclusive) DayRangeToUtc(DateTime firstDay, DateTime lastDay)
    {
        var offset = UtcOffsetMinutes;
        return (firstDay.Date.AddMinutes(-offset), lastDay.Date.AddDays(1).AddMinutes(-offset));
    }

    public static string FormatTurkeyDateTime(DateTime utcOrUnspecified, string format = "dd.MM.yyyy HH:mm") =>
        UtcToTurkey(utcOrUnspecified).ToString(format, CultureInfo.GetCultureInfo("tr-TR"));

    public static string FormatTurkeyDate(DateTime utcOrUnspecified, string format = "dd.MM.yyyy") =>
        UtcToTurkey(utcOrUnspecified).ToString(format, CultureInfo.GetCultureInfo("tr-TR"));

    /// <summary>"UTC+03:00" biçimi (ayar ekranı ve rapor notları).</summary>
    public static string FormatOffset(int minutes) =>
        $"UTC{(minutes < 0 ? "-" : "+")}{Math.Abs(minutes) / 60:00}:{Math.Abs(minutes) % 60:00}";
}
