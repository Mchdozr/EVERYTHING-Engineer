using System.Text.Json;

namespace EstokDemo.Blazor.Services;

public readonly record struct HomeDashboardCacheKey(string UserIdentity, string PermissionFingerprint);

/// <summary>
/// Aynı Blazor circuit içinde ana sayfa dashboard yüklemesini tekilleştirir.
/// Giriş sonrası birden fazla Home örneği aynı anda mount olunca API patlamasını önler.
/// </summary>
public sealed class HomeDashboardLoadCoordinator : IDisposable
{
    private static readonly TimeSpan DefaultTtl = TimeSpan.FromSeconds(45);

    private readonly object sync = new();
    private readonly TimeProvider timeProvider;
    private readonly TimeSpan ttl;
    private readonly CancellationTokenSource disposalCancellation = new();
    private Task<CachedPayload>? inFlight;
    private HomeDashboardCacheKey? inFlightKey;
    private CachedPayload? cachedValue;
    private HomeDashboardCacheKey? cachedKey;
    private DateTimeOffset expiresAt;
    private long generation;
    private bool disposed;

    public HomeDashboardLoadCoordinator()
        : this(TimeProvider.System, DefaultTtl)
    {
    }

    public HomeDashboardLoadCoordinator(TimeProvider timeProvider, TimeSpan ttl)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        if (ttl <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(ttl));

        this.timeProvider = timeProvider;
        this.ttl = ttl;
    }

    public Task<T> GetAsync<T>(
        HomeDashboardCacheKey key,
        Func<CancellationToken, Task<T>> load,
        bool force = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(load);

        Task<CachedPayload> sharedTask;
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed, this);

            if (!force
                && cachedKey == key
                && cachedValue?.ValueType == typeof(T)
                && timeProvider.GetUtcNow() < expiresAt)
            {
                return Task.FromResult(Clone<T>(cachedValue));
            }

            if (!force && inFlightKey == key && inFlight is { IsCompleted: false })
            {
                sharedTask = inFlight;
            }
            else
            {
                if (force)
                    InvalidateCore();
                else
                    generation++;

                sharedTask = ExecuteAndCacheAsync(key, load, generation);
                inFlight = sharedTask;
                inFlightKey = key;
            }
        }

        return AwaitTypedAsync<T>(sharedTask, cancellationToken);
    }

    public void Invalidate()
    {
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            InvalidateCore();
        }
    }

    public void Dispose()
    {
        lock (sync)
        {
            if (disposed)
                return;

            disposed = true;
            InvalidateCore();
            disposalCancellation.Cancel();
        }

        disposalCancellation.Dispose();
    }

    private async Task<CachedPayload> ExecuteAndCacheAsync<T>(
        HomeDashboardCacheKey key,
        Func<CancellationToken, Task<T>> load,
        long loadGeneration)
    {
        try
        {
            var value = await load(disposalCancellation.Token);
            var payload = new CachedPayload(
                typeof(T),
                JsonSerializer.SerializeToUtf8Bytes(value, typeof(T)));
            lock (sync)
            {
                if (!disposed && generation == loadGeneration)
                {
                    cachedValue = payload;
                    cachedKey = key;
                    expiresAt = timeProvider.GetUtcNow().Add(ttl);
                }
            }

            return payload;
        }
        catch
        {
            lock (sync)
            {
                if (generation == loadGeneration)
                {
                    cachedValue = null;
                    cachedKey = null;
                    expiresAt = default;
                }
            }

            throw;
        }
    }

    private static async Task<T> AwaitTypedAsync<T>(
        Task<CachedPayload> task,
        CancellationToken cancellationToken)
    {
        var value = cancellationToken.CanBeCanceled
            ? await task.WaitAsync(cancellationToken)
            : await task;
        return Clone<T>(value);
    }

    private static T Clone<T>(CachedPayload payload)
        => (T)(JsonSerializer.Deserialize(payload.Json, payload.ValueType)
            ?? throw new JsonException($"Dashboard cache değeri çözümlenemedi: {payload.ValueType.Name}"));

    private void InvalidateCore()
    {
        generation++;
        inFlight = null;
        inFlightKey = null;
        cachedValue = null;
        cachedKey = null;
        expiresAt = default;
    }

    private sealed record CachedPayload(Type ValueType, byte[] Json);
}
