namespace EstokDemo.Blazor.Services;

public sealed class BarcodeScanQueue
{
    public const int MaxDepth = 25;

    private readonly object _gate = new();
    private readonly Queue<string> _pending = new();
    private bool _draining;

    public int Count
    {
        get
        {
            lock (_gate)
                return _pending.Count;
        }
    }

    public bool IsDraining
    {
        get
        {
            lock (_gate)
                return _draining;
        }
    }

    public bool TryEnqueue(string code, out bool overflow)
    {
        overflow = false;
        if (string.IsNullOrWhiteSpace(code))
            return false;

        var trimmed = code.Trim();
        lock (_gate)
        {
            if (_pending.Count >= MaxDepth)
            {
                overflow = true;
                return false;
            }

            _pending.Enqueue(trimmed);
            return true;
        }
    }

    public async Task DrainAsync(Func<string, Task> process, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(process);

        while (true)
        {
            lock (_gate)
            {
                if (_draining)
                    return;
                _draining = true;
            }

            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    string? next;
                    lock (_gate)
                    {
                        if (!_pending.TryDequeue(out next))
                            break;
                    }

                    try
                    {
                        await process(next);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch
                    {
                        // A single scan failure must not drop the rest of the queue.
                    }
                }
            }
            finally
            {
                lock (_gate)
                    _draining = false;
            }

            lock (_gate)
            {
                if (_pending.Count == 0 || cancellationToken.IsCancellationRequested)
                    return;
            }
        }
    }
}
