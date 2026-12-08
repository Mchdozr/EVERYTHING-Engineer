namespace EstokDemo.Blazor.Services;

public sealed class HomePermissionCallbackGate : IDisposable
{
    private long currentVersion;
    private int callbackQueued;
    private int disposed;

    public long CurrentVersion => Interlocked.Read(ref currentVersion);
    public bool IsQueued => Volatile.Read(ref callbackQueued) != 0;
    public bool IsDisposed => Volatile.Read(ref disposed) != 0;

    public bool Request()
    {
        if (Volatile.Read(ref disposed) != 0)
            return false;

        Interlocked.Increment(ref currentVersion);
        if (Volatile.Read(ref disposed) != 0)
            return false;

        return Interlocked.CompareExchange(ref callbackQueued, 1, 0) == 0;
    }

    public bool Complete(long processedVersion)
    {
        Interlocked.Exchange(ref callbackQueued, 0);
        if (Volatile.Read(ref disposed) != 0 || CurrentVersion == processedVersion)
            return false;

        return Interlocked.CompareExchange(ref callbackQueued, 1, 0) == 0;
    }

    public void Dispose()
    {
        Interlocked.Exchange(ref disposed, 1);
        Interlocked.Exchange(ref callbackQueued, 0);
    }
}
