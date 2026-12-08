using EstokDemo.Infrastructure.Data;
using EstokDemo.Infrastructure.Repositories;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EstokDemo.Tests.Unit.Infrastructure.Repositories;

/// <summary>
/// OPS-18 — login kilidi veritabanında: yeniden başlatmada sıfırlanmaz, API kopyaları arasında paylaşılır.
/// SQL Server testi <c>ESTOK_TEST_SQLSERVER</c> verilirse çalışır (atomik MERGE, paralel denemeler).
/// </summary>
public sealed class LoginAttemptRepositoryTests
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(20);
    private static readonly TimeSpan Lock = TimeSpan.FromMinutes(15);

    private static ApplicationDbContext InMemory(string name) => new(new DbContextOptionsBuilder<ApplicationDbContext>()
        .UseInMemoryDatabase(name)
        .Options);

    [Fact]
    public async Task Threshold_Locks_SurvivesNewContext_AndResetUnlocks()
    {
        var db = Guid.NewGuid().ToString();
        var now = new DateTime(2026, 10, 9, 12, 0, 0, DateTimeKind.Utc);
        await using (var context = InMemory(db))
        {
            var repo = new LoginAttemptRepository(context);
            for (var i = 0; i < 4; i++)
                await repo.RegisterFailureAsync("k1", now, 5, Window, Lock);
            Assert.Null(await repo.GetLockedUntilAsync(["k1"], now));
            await repo.RegisterFailureAsync("k1", now, 5, Window, Lock);
        }

        // Yeni context = yeniden başlatılmış API: kilit hâlâ geçerli (önceden bellekteydi).
        await using (var context = InMemory(db))
        {
            var repo = new LoginAttemptRepository(context);
            Assert.Equal(now + Lock, await repo.GetLockedUntilAsync(["other", "k1"], now));
            Assert.Null(await repo.GetLockedUntilAsync(["k1"], now + Lock));

            await repo.ResetAsync(["k1"]);
            Assert.Null(await repo.GetLockedUntilAsync(["k1"], now));
        }
    }

    [Fact]
    public async Task FailuresOutsideWindow_StartCountingAgain()
    {
        await using var context = InMemory(Guid.NewGuid().ToString());
        var repo = new LoginAttemptRepository(context);
        var start = new DateTime(2026, 10, 9, 12, 0, 0, DateTimeKind.Utc);

        for (var i = 0; i < 4; i++)
            await repo.RegisterFailureAsync("k2", start, 5, Window, Lock);
        await repo.RegisterFailureAsync("k2", start + Window + TimeSpan.FromSeconds(1), 5, Window, Lock);

        Assert.Null(await repo.GetLockedUntilAsync(["k2"], start + Window + TimeSpan.FromSeconds(1)));
        Assert.Equal(1, (await context.LoginAttempts.SingleAsync(a => a.Key == "k2")).FailedCount);
    }

    [Fact]
    public async Task SqlServer_ParallelFailures_AreCountedAtomically()
    {
        var server = Environment.GetEnvironmentVariable("ESTOK_TEST_SQLSERVER");
        if (string.IsNullOrWhiteSpace(server))
            return;

        var builder = new SqlConnectionStringBuilder(server) { InitialCatalog = $"EstokLoginTest_{Guid.NewGuid():N}"[..40] };
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(builder.ConnectionString).Options;
        await using (var setup = new ApplicationDbContext(options))
            await setup.Database.MigrateAsync();

        try
        {
            var now = DateTime.UtcNow;
            await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(async () =>
            {
                await using var context = new ApplicationDbContext(options);
                await new LoginAttemptRepository(context).RegisterFailureAsync("parallel", now, 5, Window, Lock);
            })));

            await using var verify = new ApplicationDbContext(options);
            var attempt = await verify.LoginAttempts.SingleAsync(a => a.Key == "parallel");
            Assert.Equal(20, attempt.FailedCount);
            Assert.NotNull(await new LoginAttemptRepository(verify).GetLockedUntilAsync(["parallel"], now));
        }
        finally
        {
            await using var cleanup = new ApplicationDbContext(options);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }
}
