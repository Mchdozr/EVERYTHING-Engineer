namespace EstokDemo.Blazor.Services;

/// <summary>
/// Sonuç: HTTP 401 sonrası sessiz yenileme — AuthorizationMessageHandler karar verir.
/// </summary>
public enum TokenRefreshOutcome
{
    /// <summary>Yeni access token yazıldı; orijinal istek tekrarlanabilir.</summary>
    Success,

    /// <summary>Sunucu tarafı oturum yok (çıkış yapılmış / süresi dolmuş) — oturum sürdürülemez.</summary>
    FailedNoRefreshToken,

    /// <summary>API refresh'i 400/401/403 ile reddetti — oturum ölü, çıkış gerekir.</summary>
    FailedSessionRejected,

    /// <summary>Ağ/5xx vb. — kullanıcıyı çıkışa zorlama, istek 401 kalabilir.</summary>
    FailedTransient,
}
