using EstokDemo.Core.Entities;
using Xunit;

namespace EstokDemo.Tests.Unit.Security;

public class RefreshTokenTests
{
    [Fact]
    public void Create_ShouldGenerateValidEntityWithRawTokenSeparate()
    {
        var (entity, raw) = RefreshToken.Create(userId: 1, expirationDays: 7, ipAddress: "192.168.1.1");

        Assert.Equal(1, entity.UserId);
        Assert.NotEmpty(raw);
        Assert.NotEmpty(entity.Token);
        Assert.NotEqual(raw, entity.Token); // entity stores HASH not raw
        Assert.Equal("192.168.1.1", entity.CreatedByIp);
        Assert.True(entity.ExpiresAt > DateTime.UtcNow);
        Assert.True(entity.ExpiresAt <= DateTime.UtcNow.AddDays(8));
        Assert.Null(entity.RevokedAt);
        Assert.Null(entity.ReplacedByToken);
        Assert.True(entity.IsActive);
        Assert.False(entity.IsExpired);
        Assert.False(entity.IsRevoked);
    }

    [Fact]
    public void HashToken_IsDeterministic()
    {
        var raw = "abc123";
        Assert.Equal(RefreshToken.HashToken(raw), RefreshToken.HashToken(raw));
        Assert.NotEqual(RefreshToken.HashToken("abc123"), RefreshToken.HashToken("abc124"));
    }

    [Fact]
    public void Create_ShouldGenerateUniqueRawAndHashedTokens()
    {
        var tuples = Enumerable.Range(1, 10).Select(_ => RefreshToken.Create(1, 7)).ToList();
        var rawDistinct = tuples.Select(t => t.RawToken).Distinct().Count();
        var hashedDistinct = tuples.Select(t => t.Entity.Token).Distinct().Count();
        Assert.Equal(10, rawDistinct);
        Assert.Equal(10, hashedDistinct);
    }

    [Fact]
    public void Revoke_StoresHashOfReplacementRawToken()
    {
        var (entity, _) = RefreshToken.Create(1, 7);
        var replacementRaw = "new-raw-token";

        entity.Revoke("User logged out", "192.168.1.1", replacementRaw);

        Assert.NotNull(entity.RevokedAt);
        Assert.Equal("User logged out", entity.RevokedReason);
        Assert.Equal("192.168.1.1", entity.RevokedByIp);
        Assert.Equal(RefreshToken.HashToken(replacementRaw), entity.ReplacedByToken);
        Assert.NotEqual(replacementRaw, entity.ReplacedByToken);
        Assert.True(entity.IsRevoked);
        Assert.False(entity.IsActive);
    }

    [Fact]
    public void IsActive_ShouldBeFalse_WhenExpired()
    {
        var token = new RefreshToken
        {
            Token = "test-token",
            UserId = 1,
            ExpiresAt = DateTime.UtcNow.AddDays(-1)
        };
        Assert.True(token.IsExpired);
        Assert.False(token.IsActive);
    }

    [Fact]
    public void IsActive_ShouldBeFalse_WhenRevoked()
    {
        var (entity, _) = RefreshToken.Create(1, 7);
        entity.Revoke("Test revocation");
        Assert.True(entity.IsRevoked);
        Assert.False(entity.IsActive);
    }

    [Fact]
    public void IsActive_ShouldBeTrue_WhenNotExpiredAndNotRevoked()
    {
        var (entity, _) = RefreshToken.Create(1, 7);
        Assert.False(entity.IsExpired);
        Assert.False(entity.IsRevoked);
        Assert.True(entity.IsActive);
    }

    [Fact]
    public void RawToken_ShouldBeBase64_ButStoredHashIsHex()
    {
        var (entity, raw) = RefreshToken.Create(1, 7);
        var rawDecoded = Convert.FromBase64String(raw);
        Assert.Equal(64, rawDecoded.Length); // 512 bit raw

        // Hash is SHA-256 hex = 64 hex chars
        Assert.Equal(64, entity.Token.Length);
        Assert.Matches("^[0-9A-F]+$", entity.Token);
    }
}
