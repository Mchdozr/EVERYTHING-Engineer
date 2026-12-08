using EstokDemo.Blazor.Services;
using Xunit;

namespace EstokDemo.Tests.Unit.Pages;

public sealed class QuickSaleBarcodeQueueTests
{
    [Fact]
    public async Task Drain_ProcessesQueuedScansInOrder_EvenIfFirstLookupIsSlow()
    {
        var queue = new BarcodeScanQueue();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirst = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var processed = new List<string>();

        Assert.True(queue.TryEnqueue("AAA", out _));

        var drain = queue.DrainAsync(async code =>
        {
            if (code == "AAA")
            {
                started.TrySetResult();
                await releaseFirst.Task;
            }

            processed.Add(code);
        }, CancellationToken.None);

        await started.Task;
        Assert.True(queue.TryEnqueue("BBB", out _));
        releaseFirst.TrySetResult();
        await drain;

        Assert.Equal(new[] { "AAA", "BBB" }, processed);
    }

    [Fact]
    public async Task Drain_ContinuesAfterProcessorFailure()
    {
        var queue = new BarcodeScanQueue();
        Assert.True(queue.TryEnqueue("bad", out _));
        Assert.True(queue.TryEnqueue("good", out _));
        var processed = new List<string>();

        await queue.DrainAsync(code =>
        {
            if (code == "bad")
                throw new HttpRequestException("lookup failed");
            processed.Add(code);
            return Task.CompletedTask;
        }, CancellationToken.None);

        Assert.Equal(new[] { "good" }, processed);
    }

    [Fact]
    public void Enqueue_RejectsWhenFull()
    {
        var queue = new BarcodeScanQueue();
        for (var i = 0; i < BarcodeScanQueue.MaxDepth; i++)
            Assert.True(queue.TryEnqueue($"C{i}", out _));

        Assert.False(queue.TryEnqueue("overflow", out var overflow));
        Assert.True(overflow);
    }

    [Fact]
    public async Task Drain_DoesNotDropItemEnqueuedAsDrainExits()
    {
        var queue = new BarcodeScanQueue();
        var firstStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirst = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var processed = new List<string>();

        Assert.True(queue.TryEnqueue("AAA", out _));
        var drain = queue.DrainAsync(async code =>
        {
            if (code == "AAA")
            {
                firstStarted.TrySetResult();
                await releaseFirst.Task;
            }

            processed.Add(code);
        }, CancellationToken.None);

        await firstStarted.Task;
        releaseFirst.TrySetResult();
        await drain;

        Assert.True(queue.TryEnqueue("BBB", out _));
        await queue.DrainAsync(code =>
        {
            processed.Add(code);
            return Task.CompletedTask;
        }, CancellationToken.None);

        Assert.Equal(new[] { "AAA", "BBB" }, processed);
    }
}
