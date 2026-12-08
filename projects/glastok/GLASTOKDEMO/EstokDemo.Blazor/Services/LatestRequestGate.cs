namespace EstokDemo.Blazor.Services;

public sealed class LatestRequestGate : IDisposable
{
    private readonly object sync = new();
    private CancellationTokenSource? cancellation;
    private long version;

    public RequestLease Begin()
    {
        lock (sync)
        {
            cancellation?.Cancel();
            cancellation?.Dispose();
            cancellation = new CancellationTokenSource();
            return new RequestLease(++version, cancellation.Token);
        }
    }

    public bool IsCurrent(RequestLease request) =>
        Interlocked.Read(ref version) == request.Version
        && !request.CancellationToken.IsCancellationRequested;

    public void Invalidate()
    {
        lock (sync)
        {
            version++;
            cancellation?.Cancel();
            cancellation?.Dispose();
            cancellation = null;
        }
    }

    public void Dispose() => Invalidate();

    public readonly record struct RequestLease(
        long Version,
        CancellationToken CancellationToken);
}
