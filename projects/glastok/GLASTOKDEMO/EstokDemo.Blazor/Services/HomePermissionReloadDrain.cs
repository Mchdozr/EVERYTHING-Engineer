namespace EstokDemo.Blazor.Services;

public sealed class HomePermissionReloadDrain : IDisposable
{
    private readonly HomePermissionCallbackGate gate = new();
    private readonly Func<Func<Task>, Task> rendererDispatcher;
    private readonly Func<long, CancellationToken, Task> reload;
    private readonly CancellationTokenSource disposalCancellation = new();
    private int disposed;

    public HomePermissionReloadDrain(
        Func<Func<Task>, Task> rendererDispatcher,
        Func<long, CancellationToken, Task> reload)
    {
        ArgumentNullException.ThrowIfNull(rendererDispatcher);
        ArgumentNullException.ThrowIfNull(reload);
        this.rendererDispatcher = rendererDispatcher;
        this.reload = reload;
    }

    public long CurrentVersion => gate.CurrentVersion;
    public bool IsDisposed => gate.IsDisposed;

    public void Request()
    {
        if (gate.Request())
            _ = DispatchAsync();
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0)
            return;

        gate.Dispose();
        disposalCancellation.Cancel();
        disposalCancellation.Dispose();
    }

    private async Task DispatchAsync()
    {
        var observedVersion = gate.CurrentVersion;
        try
        {
            await rendererDispatcher(async () =>
            {
                do
                {
                    observedVersion = gate.CurrentVersion;
                    await reload(observedVersion, disposalCancellation.Token);
                }
                while (!gate.IsDisposed && gate.CurrentVersion != observedVersion);
            });
        }
        catch (OperationCanceledException) when (gate.IsDisposed)
        {
        }
        catch (ObjectDisposedException)
        {
        }
        catch (InvalidOperationException) when (gate.IsDisposed)
        {
        }
        finally
        {
            if (gate.Complete(observedVersion))
                _ = DispatchAsync();
        }
    }
}
