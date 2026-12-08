using System.Threading.Channels;

namespace EstokDemo.Blazor.Services;

public sealed class BarcodeLookupQueue<T> : IAsyncDisposable
{
    private readonly Channel<string> channel;
    private readonly Func<string, CancellationToken, Task<T?>> lookup;
    private readonly Func<string, T, Task> onFound;
    private readonly Func<string, Task> onNotFound;
    private readonly Func<string, Exception, Task> onFailure;
    private readonly CancellationTokenSource cancellation = new();
    private readonly Task drainTask;
    private bool disposed;

    public BarcodeLookupQueue(
        int capacity,
        Func<string, CancellationToken, Task<T?>> lookup,
        Func<string, T, Task> onFound,
        Func<string, Task> onNotFound,
        Func<string, Exception, Task> onFailure)
    {
        if (capacity < 1)
            throw new ArgumentOutOfRangeException(nameof(capacity));

        channel = Channel.CreateBounded<string>(new BoundedChannelOptions(capacity)
        {
            SingleReader = true,
            SingleWriter = false,
            FullMode = BoundedChannelFullMode.Wait
        });
        this.lookup = lookup;
        this.onFound = onFound;
        this.onNotFound = onNotFound;
        this.onFailure = onFailure;
        drainTask = Task.Run(DrainAsync);
    }

    public bool TryEnqueue(string barcode)
        => !disposed
           && !string.IsNullOrWhiteSpace(barcode)
           && channel.Writer.TryWrite(barcode);

    private async Task DrainAsync()
    {
        try
        {
            await foreach (var barcode in channel.Reader.ReadAllAsync(cancellation.Token))
            {
                try
                {
                    var item = await lookup(barcode, cancellation.Token);
                    if (item is null)
                        await onNotFound(barcode);
                    else
                        await onFound(barcode, item);
                }
                catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception exception)
                {
                    await onFailure(barcode, exception);
                }
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (disposed)
            return;

        disposed = true;
        channel.Writer.TryComplete();
        cancellation.Cancel();
        try
        {
            await drainTask;
        }
        finally
        {
            cancellation.Dispose();
        }
    }
}
