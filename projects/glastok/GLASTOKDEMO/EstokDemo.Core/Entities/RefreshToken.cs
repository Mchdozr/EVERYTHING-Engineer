using System.Security.Cryptography;
using System.Text;

namespace EstokDemo.Core.Entities;

/// <summary>
/// Refresh token entity for JWT token refresh mechanism.
/// Token DB'de SHA-256 hash olarak saklanir; raw token sadece kullaniciya gonderilen
/// cookie'de yasar. DB dump'i ile gecerli token elde edilmesi onlenir.
/// </summary>
public class RefreshToken
{
    public int Id { get; set; }

    /// <summary>
    /// The refresh token value — SHA-256 hash, base64url encoded.
    /// Plain raw token sadece HttpOnly cookie'de tutulur.
    /// </summary>
    public string Token { get; set; } = string.Empty;

    /// <summary>
    /// The user this token belongs to
    /// </summary>
    public int UserId { get; set; }

    /// <summary>
    /// When the token was created
    /// </summary>
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// When the token expires
    /// </summary>
    public DateTime ExpiresAt { get; set; }

    /// <summary>
    /// When the token was revoked (null if not revoked)
    /// </summary>
    public DateTime? RevokedAt { get; set; }

    /// <summary>
    /// The token that replaced this one (if refreshed)
    /// </summary>
    public string? ReplacedByToken { get; set; }

    /// <summary>
    /// Reason for revocation
    /// </summary>
    public string? RevokedReason { get; set; }

    /// <summary>
    /// IP address that created this token
    /// </summary>
    public string? CreatedByIp { get; set; }

    /// <summary>
    /// IP address that revoked this token
    /// </summary>
    public string? RevokedByIp { get; set; }

    // Navigation property
    public User? User { get; set; }

    /// <summary>
    /// Whether the token is currently active (not expired and not revoked)
    /// </summary>
    public bool IsActive => RevokedAt == null && !IsExpired;

    /// <summary>
    /// Whether the token is expired
    /// </summary>
    public bool IsExpired => DateTime.UtcNow >= ExpiresAt;

    /// <summary>
    /// Whether the token has been revoked
    /// </summary>
    public bool IsRevoked => RevokedAt != null;

    /// <summary>
    /// Creates a new refresh token. Donulen tuple:
    ///   - Entity: DB'ye yazilacak (Token alani SHA-256 hash).
    ///   - RawToken: Kullaniciya cookie'de gonderilecek (plain).
    /// Caller raw token'i istemciye verir, entity'yi repository'ye yazar.
    /// </summary>
    public static (RefreshToken Entity, string RawToken) Create(int userId, int expirationDays = 7, string? ipAddress = null)
    {
        var raw = GenerateRawToken();
        var entity = new RefreshToken
        {
            Token = HashToken(raw),
            UserId = userId,
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddDays(expirationDays),
            CreatedByIp = ipAddress
        };
        return (entity, raw);
    }

    /// <summary>
    /// Verilen ham token'in SHA-256 hash'ini hex string olarak doner.
    /// Repository lookup'inda da bu fonksiyon kullanilir.
    /// </summary>
    public static string HashToken(string rawToken)
    {
        if (string.IsNullOrEmpty(rawToken))
            throw new ArgumentException("Token bos olamaz.", nameof(rawToken));

        var bytes = Encoding.UTF8.GetBytes(rawToken);
        var hash = SHA256.HashData(bytes);
        return Convert.ToHexString(hash);
    }

    private static string GenerateRawToken()
    {
        var randomBytes = new byte[64];
        using var rng = RandomNumberGenerator.Create();
        rng.GetBytes(randomBytes);
        return Convert.ToBase64String(randomBytes);
    }

    /// <summary>
    /// Revokes the token. <paramref name="replacementRawToken"/> verilirse hash'i kaydedilir.
    /// </summary>
    public void Revoke(string? reason = null, string? ipAddress = null, string? replacementRawToken = null)
    {
        RevokedAt = DateTime.UtcNow;
        RevokedReason = reason;
        RevokedByIp = ipAddress;
        ReplacedByToken = replacementRawToken != null ? HashToken(replacementRawToken) : null;
    }
}
