using EstokDemo.Blazor.Services;
using Xunit;

namespace EstokDemo.Tests.Unit.Services;

public sealed class HomeDashboardLoadCoordinatorTests
{
    private static readonly HomeDashboardCacheKey Key = new("user-1", "perm-a");

    [Fact]
    public async Task GetAsync_ShouldDeduplicateInflightAndCacheWithinTtl()
    {
        var time = new MutableTimeProvider();
        using var coordinator = new HomeDashboardLoadCoordinator(time, TimeSpan.FromSeconds(45));
        var completion = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;

        Task<int> Load(CancellationToken _)
        {
            calls++;
            return completion.Task;
        }

        var first = coordinator.GetAsync(Key, Load);
        var second = coordinator.GetAsync(Key, Load);
        completion.SetResult(42);

        Assert.Equal(42, await first);
        Assert.Equal(42, await second);
        Assert.Equal(42, await coordinator.GetAsync(Key, Load));
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task GetAsync_ShouldReloadAfterTtlAndWhenForced()
    {
        var time = new MutableTimeProvider();
        using var coordinator = new HomeDashboardLoadCoordinator(time, TimeSpan.FromSeconds(30));
        var calls = 0;
        Task<int> Load(CancellationToken _)
            => Task.FromResult(++calls);

        Assert.Equal(1, await coordinator.GetAsync(Key, Load));
        time.Advance(TimeSpan.FromSeconds(31));
        Assert.Equal(2, await coordinator.GetAsync(Key, Load));
        Assert.Equal(3, await coordinator.GetAsync(Key, Load, force: true));
    }

    [Fact]
    public async Task GetAsync_ShouldNotCacheFailedTask()
    {
        using var coordinator = new HomeDashboardLoadCoordinator();
        var calls = 0;

        async Task<int> Load(CancellationToken _)
        {
            await Task.Yield();
            calls++;
            if (calls == 1)
                throw new InvalidOperationException("boom");
            return 7;
        }

        await Assert.ThrowsAsync<InvalidOperationException>(() => coordinator.GetAsync(Key, Load));
        Assert.Equal(7, await coordinator.GetAsync(Key, Load));
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task Dispose_ShouldCancelCoordinatorOwnedLoad()
    {
        var coordinator = new HomeDashboardLoadCoordinator();
        var canceled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var load = coordinator.GetAsync<int>(Key, async token =>
        {
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
                return 0;
            }
            catch (OperationCanceledException)
            {
                canceled.SetResult();
                throw;
            }
        });

        coordinator.Dispose();

        await canceled.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => load);
    }

    [Fact]
    public async Task GetAsync_ShouldSeparateUsersAndPermissionFingerprints()
    {
        using var coordinator = new HomeDashboardLoadCoordinator();
        var calls = 0;
        Task<int> Load(CancellationToken _) => Task.FromResult(++calls);

        Assert.Equal(1, await coordinator.GetAsync(new("user-1", "perm-a"), Load));
        Assert.Equal(2, await coordinator.GetAsync(new("user-2", "perm-a"), Load));
        Assert.Equal(3, await coordinator.GetAsync(new("user-2", "perm-b"), Load));
        Assert.Equal(3, calls);
    }

    [Fact]
    public async Task GetAsync_ShouldReturnIndependentCopiesOfMutableValues()
    {
        using var coordinator = new HomeDashboardLoadCoordinator();
        var original = await coordinator.GetAsync(
            Key,
            _ => Task.FromResult(new MutableValue { Items = ["first"] }));
        original.Items.Add("mutated");

        var cached = await coordinator.GetAsync(
            Key,
            _ => Task.FromResult(new MutableValue { Items = ["unexpected"] }));

        Assert.Equal(["first"], cached.Items);
        Assert.NotSame(original, cached);
    }

    [Fact]
    public async Task Invalidate_ShouldPreventSupersededInflightValueFromReplacingNewCache()
    {
        using var coordinator = new HomeDashboardLoadCoordinator();
        var oldCompletion = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var newCompletion = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var oldKey = new HomeDashboardCacheKey("user-1", "perm-old");
        var newKey = new HomeDashboardCacheKey("user-1", "perm-new");

        var oldLoad = coordinator.GetAsync(oldKey, _ => oldCompletion.Task);
        coordinator.Invalidate();
        var newLoad = coordinator.GetAsync(newKey, _ => newCompletion.Task);
        newCompletion.SetResult(2);
        Assert.Equal(2, await newLoad);
        oldCompletion.SetResult(1);
        Assert.Equal(1, await oldLoad);

        var cached = await coordinator.GetAsync(newKey, _ => Task.FromResult(3));
        Assert.Equal(2, cached);
    }

    private sealed class MutableTimeProvider : TimeProvider
    {
        private DateTimeOffset utcNow = DateTimeOffset.UtcNow;

        public override DateTimeOffset GetUtcNow() => utcNow;

        public void Advance(TimeSpan duration) => utcNow += duration;
    }

    private sealed class MutableValue
    {
        public List<string> Items { get; set; } = [];
    }
}
