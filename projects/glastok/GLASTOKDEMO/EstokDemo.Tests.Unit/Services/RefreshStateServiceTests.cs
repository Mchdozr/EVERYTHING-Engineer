using EstokDemo.Blazor.Services;
using Xunit;

namespace EstokDemo.Tests.Unit.Services;

/// <summary>
/// RefreshStateService is the silent-refresh concurrency guard. The contract:
/// concurrent callers share a single underlying refresh task (no thundering herd),
/// each call gets the same outcome, and the slot is reusable after completion.
/// </summary>
public class RefreshStateServiceTests
{
    [Fact]
    public async Task RefreshOnceAsync_SingleCaller_ReturnsResultOfFunc()
    {
        var service = new RefreshStateService();

        var result = await service.RefreshOnceAsync(() =>
            Task.FromResult(TokenRefreshOutcome.Success));

        Assert.Equal(TokenRefreshOutcome.Success, result);
    }

    [Fact]
    public async Task RefreshOnceAsync_FuncReturnsFailure_PropagatesOutcome()
    {
        var service = new RefreshStateService();

        var result = await service.RefreshOnceAsync(() =>
            Task.FromResult(TokenRefreshOutcome.FailedTransient));

        Assert.Equal(TokenRefreshOutcome.FailedTransient, result);
    }

    [Fact]
    public async Task RefreshOnceAsync_ConcurrentCallers_OnlyExecuteFuncOnce()
    {
        var service = new RefreshStateService();
        var executionCount = 0;
        var outcomeGate = new TaskCompletionSource<TokenRefreshOutcome>();

        Task<TokenRefreshOutcome> SharedRefresh()
        {
            Interlocked.Increment(ref executionCount);
            return outcomeGate.Task;
        }

        var callers = Enumerable.Range(0, 5)
            .Select(_ => Task.Run(() => service.RefreshOnceAsync(SharedRefresh)))
            .ToArray();

        await Task.Delay(50);

        outcomeGate.SetResult(TokenRefreshOutcome.Success);
        var results = await Task.WhenAll(callers);

        Assert.All(results, r => Assert.Equal(TokenRefreshOutcome.Success, r));
        Assert.Equal(1, executionCount);
    }

    [Fact]
    public async Task RefreshOnceAsync_AfterCompletion_AllowsSubsequentRefresh()
    {
        var service = new RefreshStateService();
        var executionCount = 0;

        Task<TokenRefreshOutcome> CountedRefresh()
        {
            Interlocked.Increment(ref executionCount);
            return Task.FromResult(TokenRefreshOutcome.Success);
        }

        await service.RefreshOnceAsync(CountedRefresh);
        await service.RefreshOnceAsync(CountedRefresh);

        Assert.Equal(2, executionCount);
    }

    [Fact]
    public async Task RefreshOnceAsync_FuncThrows_ExceptionPropagatesAndSlotReleased()
    {
        var service = new RefreshStateService();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.RefreshOnceAsync(() => throw new InvalidOperationException("test")));

        var result = await service.RefreshOnceAsync(() =>
            Task.FromResult(TokenRefreshOutcome.Success));
        Assert.Equal(TokenRefreshOutcome.Success, result);
    }
}
