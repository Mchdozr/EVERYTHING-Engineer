namespace EstokDemo.Blazor.Configuration;

public class SessionExpiryOptions
{
    public const string SectionName = "SessionExpiry";

    /// <summary>Access token bitiminden kaç saniye önce uyarı gösterilir.</summary>
    public int WarnBeforeExpirySeconds { get; set; } = 120;

    /// <summary>Arka plan kontrol aralığı (saniye).</summary>
    public int CheckIntervalSeconds { get; set; } = 15;

    /// <summary>"Daha sonra" seçilince uyarıyı ne kadar ertele (saniye).</summary>
    public int SnoozeSeconds { get; set; } = 90;
}
