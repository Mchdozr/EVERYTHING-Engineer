namespace EstokDemo.Core.Interfaces;

public interface ILoginAttemptRepository
{
    /// <summary>Anahtarlardan herhangi biri kilitliyse en geç kilit bitişi (UTC); yoksa null.</summary>
    Task<DateTime?> GetLockedUntilAsync(IReadOnlyCollection<string> keys, DateTime now, CancellationToken cancellationToken = default);

    /// <summary>
    /// Başarısız denemeyi atomik kaydeder. Son başarısız denemeden <paramref name="window"/> geçtiyse sayaç
    /// sıfırdan başlar; sayaç <paramref name="threshold"/>'a ulaşınca anahtar <paramref name="lockDuration"/> kilitlenir.
    /// </summary>
    Task RegisterFailureAsync(string key, DateTime now, int threshold, TimeSpan window, TimeSpan lockDuration,
        CancellationToken cancellationToken = default);

    Task ResetAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken = default);
}
