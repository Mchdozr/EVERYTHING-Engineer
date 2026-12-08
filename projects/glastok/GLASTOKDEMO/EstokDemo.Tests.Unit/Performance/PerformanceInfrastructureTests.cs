using EstokDemo.API.Options;
using EstokDemo.API.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EstokDemo.Tests.Unit.Performance;

public class PerformanceInfrastructureTests
{
    [Theory]
    [InlineData("Development", "true")]
    [InlineData("Production", "true")]
    [InlineData("Performance", null)]
    [InlineData("Performance", "false")]
    public void PerformanceSeed_ShouldRemainDisabled_WithoutBothGuards(string environment, string? enabled)
    {
        Assert.False(PerformanceDataSeedOptions.ShouldRun(environment, enabled));
    }

    [Fact]
    public void PerformanceSeed_ShouldRun_OnlyWithPerformanceEnvironmentAndExplicitOptIn()
    {
        Assert.True(PerformanceDataSeedOptions.ShouldRun("Performance", "true"));
    }

    [Fact]
    public void PerformanceSeed_ShouldParseConfiguredTargets()
    {
        var values = new Dictionary<string, string?>
        {
            ["PERFORMANCE_PRODUCT_COUNT"] = "12000",
            ["PERFORMANCE_MOVEMENT_COUNT"] = "1500000",
            ["PERFORMANCE_NOTIFICATION_COUNT"] = "125000",
            ["PERFORMANCE_SEED_BATCH_SIZE"] = "2500"
        };

        var options = PerformanceDataSeedOptions.FromEnvironment(values.GetValueOrDefault);

        Assert.Equal(12000, options.ProductCount);
        Assert.Equal(1500000, options.MovementCount);
        Assert.Equal(125000, options.NotificationCount);
        Assert.Equal(2500, options.BatchSize);
    }

    [Fact]
    public void PerformanceRateLimits_ShouldBeBypassed_WhileProductionRemainsLimited()
    {
        Assert.True(RateLimitEnvironmentPolicy.ShouldBypassCapacityLimiter("Performance"));
        Assert.True(RateLimitEnvironmentPolicy.ShouldBypassGlobalLimiter("Performance"));

        Assert.False(RateLimitEnvironmentPolicy.ShouldBypassCapacityLimiter("Production"));
        Assert.False(RateLimitEnvironmentPolicy.ShouldBypassGlobalLimiter("Production"));
        Assert.Equal(60, RateLimitEnvironmentPolicy.GetReportPermitLimit("Production"));
        Assert.Equal(30, RateLimitEnvironmentPolicy.GetSearchPermitLimit("Production"));
        Assert.Equal(240, RateLimitEnvironmentPolicy.GetGlobalPermitLimit("Production"));

        Assert.False(RateLimitEnvironmentPolicy.ShouldBypassCapacityLimiter("Development"));
        Assert.True(RateLimitEnvironmentPolicy.ShouldBypassGlobalLimiter("Development"));
    }

    [Fact]
    public async Task PerformanceSeeder_ShouldBeIdempotent_BatchedAndClearTracker()
    {
        var store = new InMemoryPerformanceDataStore();
        var seeder = new PerformanceDataSeeder(
            store,
            NullLogger<PerformanceDataSeeder>.Instance);
        var options = new PerformanceDataSeedOptions(
            ProductCount: 5,
            MovementCount: 12,
            NotificationCount: 7,
            BatchSize: 3);

        await seeder.SeedAsync(options);
        var firstCounts = store.Counts;
        var firstInsertCalls = store.InsertCalls;
        await seeder.SeedAsync(options);

        Assert.Equal((5, 12, 7), firstCounts);
        Assert.Equal(firstCounts, store.Counts);
        Assert.Equal(firstInsertCalls, store.InsertCalls);
        Assert.True(store.ClearTrackerCalls >= 3);
        Assert.All(store.BatchSizes, size => Assert.InRange(size, 1, options.BatchSize));
    }

    [Fact]
    public async Task PerformanceSeeder_ShouldSerializeConcurrentRuns()
    {
        var store = new InMemoryPerformanceDataStore(delayBatches: true);
        var options = new PerformanceDataSeedOptions(5, 12, 7, 3);
        var first = new PerformanceDataSeeder(store, NullLogger<PerformanceDataSeeder>.Instance);
        var second = new PerformanceDataSeeder(store, NullLogger<PerformanceDataSeeder>.Instance);

        await Task.WhenAll(first.SeedAsync(options), second.SeedAsync(options));

        Assert.Equal((5, 12, 7), store.Counts);
        Assert.Equal(2, store.LockAcquisitions);
        Assert.Equal(2, store.LockReleases);
        Assert.Equal(1, store.MaxConcurrentLockHolders);
    }

    [Fact]
    public async Task PerformanceSeeder_ShouldReleaseLock_WhenSeedFails()
    {
        var store = new InMemoryPerformanceDataStore(throwOnFirstProductBatch: true);
        var seeder = new PerformanceDataSeeder(store, NullLogger<PerformanceDataSeeder>.Instance);
        var options = new PerformanceDataSeedOptions(2, 2, 2, 1);

        await Assert.ThrowsAsync<InvalidOperationException>(() => seeder.SeedAsync(options));
        await seeder.SeedAsync(options).WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Equal(2, store.LockAcquisitions);
        Assert.Equal(2, store.LockReleases);
        Assert.Equal((2, 2, 2), store.Counts);
    }

    [Fact]
    public void K6Scripts_ShouldRequireAuthenticationAndUseApiPort()
    {
        var root = FindProjectRoot();
        foreach (var name in new[] { "smoke-test.js", "load-test.js", "stress-test.js", "dashboard-test.js" })
        {
            var content = File.ReadAllText(Path.Combine(root, "tests", "k6", name));
            Assert.Contains("http://localhost:5015", content);
            Assert.Contains("export function setup()", content);
            Assert.Contains("auth_errors", content);
            Assert.Contains("login(BASE_URL)", content);
            Assert.Contains("authParams(", content);
            Assert.Contains("response_size", content);
            Assert.DoesNotContain("http.post(`${BASE_URL}/api/", content);
            Assert.DoesNotContain("http.put(`${BASE_URL}/api/", content);
            Assert.DoesNotContain("http.del(`${BASE_URL}/api/", content);
        }

        var authHelper = File.ReadAllText(Path.Combine(root, "tests", "k6", "lib", "auth.js"));
        Assert.Contains("PERF_USERNAME", authHelper);
        Assert.Contains("PERF_PASSWORD", authHelper);
        Assert.Contains("/api/auth/login", authHelper);
        Assert.Contains("Authorization", authHelper);
        Assert.Contains("json('token')", authHelper);

        var metricsHelper = File.ReadAllText(Path.Combine(root, "tests", "k6", "lib", "http-metrics.js"));
        Assert.Contains("utf8ByteLength", metricsHelper);
        Assert.Contains("addResponseMetrics", metricsHelper);

        foreach (var name in new[] { "smoke-test.js", "load-test.js", "stress-test.js", "dashboard-test.js" })
        {
            var content = File.ReadAllText(Path.Combine(root, "tests", "k6", name));
            Assert.Contains("addResponseMetrics", content);
            Assert.DoesNotContain("body.length", content);
        }
    }

    [Fact]
    public void ProductionWorkflows_ShouldRequireGuardedImmutableTargets()
    {
        var projectRoot = FindProjectRoot();
        var repositoryRoot = Directory.GetParent(projectRoot)!.FullName;
        var deploy = File.ReadAllText(Path.Combine(
            repositoryRoot, ".github", "workflows", "deploy-production.yml"));
        Assert.Contains("workflow_run", deploy);
        Assert.Contains("git pull origin main", deploy);

        var performancePath = Path.Combine(repositoryRoot, ".github", "workflows", "performance.yml");
        var bootstrapPath = Path.Combine(repositoryRoot, ".github", "workflows", "bootstrap-plesk-migrate.yml");
        if (!File.Exists(performancePath) || !File.Exists(bootstrapPath))
            return;

        var performance = File.ReadAllText(performancePath);
        Assert.Contains("PERF_STAGING_ALLOWED_HOSTS", performance);
        Assert.Contains("validate-staging-target.mjs", performance);
        Assert.Contains("check-staging-health.mjs", performance);

        var bootstrap = File.ReadAllText(bootstrapPath);
        Assert.Contains("MIGRATE-PRODUCTION", bootstrap);
        Assert.Contains("environment: production", bootstrap);
        Assert.Contains("commit_sha", bootstrap);
        Assert.Contains("git checkout --detach", bootstrap);
        Assert.Contains("ENABLE_AUTO_MIGRATION=false", bootstrap);
        Assert.DoesNotContain("git pull origin main", bootstrap);
    }

    private static string FindProjectRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "tests", "k6")))
                return directory.FullName;
            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("tests/k6 klasörü bulunamadı.");
    }

    private sealed class InMemoryPerformanceDataStore : IPerformanceDataStore
    {
        private readonly SemaphoreSlim seedLock = new(1, 1);
        private readonly HashSet<int> products = [];
        private readonly bool delayBatches;
        private bool throwOnFirstProductBatch;
        private int movements;
        private int notifications;
        private int currentLockHolders;

        public InMemoryPerformanceDataStore(
            bool delayBatches = false,
            bool throwOnFirstProductBatch = false)
        {
            this.delayBatches = delayBatches;
            this.throwOnFirstProductBatch = throwOnFirstProductBatch;
        }

        public (int Products, int Movements, int Notifications) Counts =>
            (products.Count, movements, notifications);

        public int InsertCalls { get; private set; }
        public int ClearTrackerCalls { get; private set; }
        public int LockAcquisitions { get; private set; }
        public int LockReleases { get; private set; }
        public int MaxConcurrentLockHolders { get; private set; }
        public List<int> BatchSizes { get; } = [];

        public async Task<IAsyncDisposable> AcquireSeedLockAsync(CancellationToken cancellationToken)
        {
            await seedLock.WaitAsync(cancellationToken);
            LockAcquisitions++;
            currentLockHolders++;
            MaxConcurrentLockHolders = Math.Max(MaxConcurrentLockHolders, currentLockHolders);
            return new AsyncAction(async () =>
            {
                await Task.Yield();
                currentLockHolders--;
                LockReleases++;
                seedLock.Release();
            });
        }

        public Task EnsurePrerequisitesAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public async Task UpsertProductsAsync(int start, int count, CancellationToken cancellationToken)
        {
            if (throwOnFirstProductBatch)
            {
                throwOnFirstProductBatch = false;
                throw new InvalidOperationException("Beklenen test hatası.");
            }
            if (delayBatches)
                await Task.Delay(10, cancellationToken);
            var before = products.Count;
            for (var index = start; index < start + count; index++)
                products.Add(index);
            RecordInsert(products.Count - before);
        }

        public Task UpsertStockLevelsAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<int> GetMovementCountAsync(CancellationToken cancellationToken) =>
            Task.FromResult(movements);

        public Task InsertMovementsAsync(int start, int count, CancellationToken cancellationToken)
        {
            movements += count;
            RecordInsert(count);
            return Task.CompletedTask;
        }

        public Task<int> GetNotificationCountAsync(CancellationToken cancellationToken) =>
            Task.FromResult(notifications);

        public Task InsertNotificationsAsync(int start, int count, CancellationToken cancellationToken)
        {
            notifications += count;
            RecordInsert(count);
            return Task.CompletedTask;
        }

        public void ClearTracker() => ClearTrackerCalls++;

        private void RecordInsert(int count)
        {
            if (count == 0)
                return;
            InsertCalls++;
            BatchSizes.Add(count);
        }
    }

    private sealed class AsyncAction(Func<ValueTask> action) : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => action();
    }
}
