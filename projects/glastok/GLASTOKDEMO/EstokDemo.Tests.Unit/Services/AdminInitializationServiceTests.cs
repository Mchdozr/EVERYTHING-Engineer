using EstokDemo.API.Services;
using EstokDemo.Core.Entities;
using EstokDemo.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EstokDemo.Tests.Unit.Services;

/// <summary>
/// OPS-14 — mevcut admin şifresi her açılışta ADMIN_PASSWORD'a sıfırlanmamalı.
/// OPS-15 — migration'daki bilinen hash'li seed admin, ADMIN_PASSWORD olmadan açık kalmamalı.
/// </summary>
public sealed class AdminInitializationServiceTests : IDisposable
{
    private const string SeededHash = "$2a$11$NfgDFM2ILK8poEoomqleuOMByYqTWjyHKiLpojXe4Uvqqwt.BqSQG";
    private const string EnvPassword = "Env!Sifre2026";
    private const string CustomerPassword = "Musteri!Sifre9";
    private readonly ApplicationDbContext _ctx;

    public AdminInitializationServiceTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        _ctx = new ApplicationDbContext(options);
    }

    public void Dispose() => _ctx.Dispose();

    private AdminInitializationService Create(string? password = EnvPassword, string? reset = null)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [AdminInitializationService.AdminPasswordKey] = password,
                [AdminInitializationService.AdminPasswordResetKey] = reset
            })
            .Build();
        return new AdminInitializationService(_ctx, configuration, NullLogger<AdminInitializationService>.Instance);
    }

    private async Task<User> AddAdmin(string passwordHash)
    {
        var admin = new User
        {
            Username = "admin",
            Email = "admin@estokdemo.com",
            PasswordHash = passwordHash,
            Role = UserRole.Admin
        };
        _ctx.Users.Add(admin);
        await _ctx.SaveChangesAsync();
        return admin;
    }

    [Fact]
    public async Task ExistingAdmin_PasswordNotResetOnRestart()
    {
        var admin = await AddAdmin(BCrypt.Net.BCrypt.HashPassword(CustomerPassword));

        await Create().InitializeAdminUserAsync();

        Assert.True(BCrypt.Net.BCrypt.Verify(CustomerPassword, admin.PasswordHash));
        Assert.False(BCrypt.Net.BCrypt.Verify(EnvPassword, admin.PasswordHash));
    }

    [Fact]
    public async Task ResetFlag_ResetsPasswordToEnvValue()
    {
        var admin = await AddAdmin(BCrypt.Net.BCrypt.HashPassword(CustomerPassword));

        await Create(reset: "true").InitializeAdminUserAsync();

        Assert.True(BCrypt.Net.BCrypt.Verify(EnvPassword, admin.PasswordHash));
    }

    [Fact]
    public async Task SeededAdmin_IsReplacedWithEnvPassword()
    {
        var admin = await AddAdmin(SeededHash);

        await Create().InitializeAdminUserAsync();

        Assert.NotEqual(SeededHash, admin.PasswordHash);
        Assert.True(BCrypt.Net.BCrypt.Verify(EnvPassword, admin.PasswordHash));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("zayif")]
    public async Task SeededAdmin_WithoutValidEnvPassword_FailsStartup(string? password)
    {
        await AddAdmin(SeededHash);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Create(password).InitializeAdminUserAsync());
    }

    [Fact]
    public async Task NoAdmin_CreatesFromEnvPassword()
    {
        await Create().InitializeAdminUserAsync();

        var admin = await _ctx.Users.SingleAsync(u => u.Username == "admin");
        Assert.Equal(UserRole.Admin, admin.Role);
        Assert.True(BCrypt.Net.BCrypt.Verify(EnvPassword, admin.PasswordHash));
    }

    [Fact]
    public async Task NoAdmin_WithoutEnvPassword_FailsStartup()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => Create(password: null).InitializeAdminUserAsync());
    }
}
