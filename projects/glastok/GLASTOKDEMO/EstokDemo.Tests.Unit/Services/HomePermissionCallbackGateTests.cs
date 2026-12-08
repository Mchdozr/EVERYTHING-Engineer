using EstokDemo.Blazor.Services;
using Xunit;

namespace EstokDemo.Tests.Unit.Services;

public sealed class HomePermissionCallbackGateTests
{
    [Fact]
    public void Request_ShouldCoalesceConcurrentCallbacksWithoutLosingVersion()
    {
        var gate = new HomePermissionCallbackGate();
        var queued = 0;

        Parallel.For(0, 100, _ =>
        {
            if (gate.Request())
                Interlocked.Increment(ref queued);
        });

        Assert.Equal(1, queued);
        Assert.Equal(100, gate.CurrentVersion);
    }

    [Fact]
    public void Complete_ShouldRequestAnotherDispatch_WhenCallbackArrivedDuringProcessing()
    {
        var gate = new HomePermissionCallbackGate();
        Assert.True(gate.Request());
        var processedVersion = gate.CurrentVersion;

        Assert.False(gate.Request());
        Assert.True(gate.Complete(processedVersion));
        Assert.False(gate.Complete(gate.CurrentVersion));
    }

    [Fact]
    public void Dispose_ShouldRejectCallbacksAndRedispatch()
    {
        var gate = new HomePermissionCallbackGate();
        Assert.True(gate.Request());
        var processedVersion = gate.CurrentVersion;

        gate.Dispose();

        Assert.False(gate.Request());
        Assert.False(gate.Complete(processedVersion));
    }
}
