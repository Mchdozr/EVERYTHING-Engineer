using EstokDemo.Blazor.Services;
using Xunit;

namespace EstokDemo.Tests.Unit.Services;

public sealed class HomePermissionReloadDrainTests
{
    [Fact]
    public async Task Request_DuringRendererCompletionGap_ShouldGuaranteeSecondLoad()
    {
        var rendererWorkCompleted = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseRenderer = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var secondLoad = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;

        async Task Dispatch(Func<Task> work)
        {
            await work();
            if (Interlocked.CompareExchange(ref calls, 0, 0) == 1)
            {
                rendererWorkCompleted.TrySetResult();
                await releaseRenderer.Task;
            }
        }

        using var drain = new HomePermissionReloadDrain(
            Dispatch,
            (_, _) =>
            {
                if (Interlocked.Increment(ref calls) == 2)
                    secondLoad.TrySetResult();
                return Task.CompletedTask;
            });

        drain.Request();
        await rendererWorkCompleted.Task.WaitAsync(TimeSpan.FromSeconds(10));
        drain.Request();
        releaseRenderer.SetResult();

        await secondLoad.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task ContinuousEvents_DuringLoad_ShouldCoalesceIntoOneFollowUpLoad()
    {
        var firstLoadStarted = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirstLoad = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var secondLoad = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;

        using var drain = new HomePermissionReloadDrain(
            work => work(),
            async (_, _) =>
            {
                var call = Interlocked.Increment(ref calls);
                if (call == 1)
                {
                    firstLoadStarted.SetResult();
                    await releaseFirstLoad.Task;
                }
                else if (call == 2)
                {
                    secondLoad.SetResult();
                }
            });

        drain.Request();
        await firstLoadStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Parallel.For(0, 100, _ => drain.Request());
        releaseFirstLoad.SetResult();

        await secondLoad.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(2, calls);
    }
}
