using System.Security.Claims;
using EstokDemo.API.Security;
using EstokDemo.Core.Entities;
using EstokDemo.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Xunit;

namespace EstokDemo.Tests.Unit.Security;

/// <summary>
/// GÜV-02 — pasifleştirilen kullanıcı elindeki access token ile çalışmaya devam edemez.
/// GÜV-03 — rol/izin/şifre değişikliğinde (damga yenilenir) eski token reddedilir.
/// </summary>
public sealed class UserSessionValidatorTests : IDisposable
{
    private readonly ApplicationDbContext _ctx;
    private readonly MemoryCache _cache = new(new MemoryCacheOptions());

    public UserSessionValidatorTests()
    {
        _ctx = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);
    }

    public void Dispose()
    {
        _ctx.Dispose();
        _cache.Dispose();
    }

    private async Task<User> AddUser()
    {
        var user = new User { Username = "depo1", Email = "depo1@test.local", PasswordHash = "x", Role = UserRole.Warehouse };
        _ctx.Users.Add(user);
        await _ctx.SaveChangesAsync();
        return user;
    }

    private static ClaimsPrincipal Token(int userId, string? stamp)
    {
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, userId.ToString()) };
        if (stamp != null)
            claims.Add(new Claim(UserSessionValidator.SecurityStampClaim, stamp));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "jwt"));
    }

    [Fact]
    public async Task ActiveUser_WithCurrentStamp_IsValid()
    {
        var user = await AddUser();

        Assert.True(await new UserSessionValidator(_ctx, _cache).IsValidAsync(Token(user.Id, user.SecurityStamp)));
    }

    [Fact]
    public async Task DeactivatedUser_IsRejected_AfterInvalidate()
    {
        var user = await AddUser();
        var validator = new UserSessionValidator(_ctx, _cache);
        var token = Token(user.Id, user.SecurityStamp);
        Assert.True(await validator.IsValidAsync(token));

        user.IsActive = false;
        user.RotateSecurityStamp();
        await _ctx.SaveChangesAsync();
        validator.Invalidate(user.Id);

        Assert.False(await validator.IsValidAsync(token));
    }

    [Fact]
    public async Task RotatedStamp_RejectsOldToken_AcceptsNewOne()
    {
        var user = await AddUser();
        var validator = new UserSessionValidator(_ctx, _cache);
        var oldStamp = user.SecurityStamp;

        user.RotateSecurityStamp();
        await _ctx.SaveChangesAsync();
        validator.Invalidate(user.Id);

        Assert.NotEqual(oldStamp, user.SecurityStamp);
        Assert.False(await validator.IsValidAsync(Token(user.Id, oldStamp)));
        Assert.True(await validator.IsValidAsync(Token(user.Id, user.SecurityStamp)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task TokenWithoutStamp_IsRejected(string? stamp)
    {
        var user = await AddUser();

        Assert.False(await new UserSessionValidator(_ctx, _cache).IsValidAsync(Token(user.Id, stamp)));
    }

    [Fact]
    public async Task UnknownUser_IsRejected()
    {
        Assert.False(await new UserSessionValidator(_ctx, _cache).IsValidAsync(Token(404, "abc")));
    }
}
