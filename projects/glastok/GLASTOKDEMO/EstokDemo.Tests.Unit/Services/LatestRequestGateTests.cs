using EstokDemo.Blazor.Services;
using Xunit;

namespace EstokDemo.Tests.Unit.Services;

public sealed class LatestRequestGateTests
{
    [Fact]
    public async Task LaterRequest_ShouldWinWhenEarlierCompletesLast()
    {
        using var gate = new LatestRequestGate();
        var firstRelease = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var secondRelease = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var value = string.Empty;

        var first = gate.Begin();
        var firstTask = ApplyAfterAsync(first, firstRelease.Task, "old");
        var second = gate.Begin();
        var secondTask = ApplyAfterAsync(second, secondRelease.Task, "new");

        secondRelease.SetResult();
        await secondTask;
        firstRelease.SetResult();
        await firstTask;

        Assert.True(first.CancellationToken.IsCancellationRequested);
        Assert.Equal("new", value);

        async Task ApplyAfterAsync(
            LatestRequestGate.RequestLease request,
            Task release,
            string candidate)
        {
            await release;
            if (gate.IsCurrent(request))
                value = candidate;
        }
    }

    [Fact]
    public void Invalidate_ShouldCancelCurrentRequest()
    {
        using var gate = new LatestRequestGate();
        var request = gate.Begin();

        gate.Invalidate();

        Assert.True(request.CancellationToken.IsCancellationRequested);
        Assert.False(gate.IsCurrent(request));
    }
}
