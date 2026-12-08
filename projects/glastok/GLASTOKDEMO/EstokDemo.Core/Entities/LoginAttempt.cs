namespace EstokDemo.Core.Entities;

/// <summary>
/// Başarısız giriş sayacı ve kilit (OPS-18). Önceden bellekte tutuluyordu: her yeniden başlatmada
/// sıfırlanıyor ve birden fazla API kopyası arasında paylaşılmıyordu. Anahtar "IP + kullanıcı adı"
/// veya yalnızca kullanıcı adıdır (AuthController).
/// </summary>
public class LoginAttempt
{
    public string Key { get; set; } = string.Empty;
    public int FailedCount { get; set; }
    public DateTime LastFailureAt { get; set; }
    public DateTime? LockedUntil { get; set; }
}
