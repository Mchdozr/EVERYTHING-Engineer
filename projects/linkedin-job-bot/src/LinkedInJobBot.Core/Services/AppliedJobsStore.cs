using System.Text.Json;
using LinkedInJobBot.Core.Models;

namespace LinkedInJobBot.Core.Services;

public interface IAppliedJobsStore
{
    Task<HashSet<string>> LoadAppliedJobIdsAsync(CancellationToken cancellationToken = default);
    Task SaveAppliedJobAsync(string jobId, CancellationToken cancellationToken = default);
}

public sealed class AppliedJobsStore : IAppliedJobsStore
{
    private readonly string _filePath;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public AppliedJobsStore(string filePath)
    {
        _filePath = filePath;
        var dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }
    }

    public async Task<HashSet<string>> LoadAppliedJobIdsAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(_filePath))
        {
            return [];
        }

        await using var stream = File.OpenRead(_filePath);
        var ids = await JsonSerializer.DeserializeAsync<List<string>>(stream, cancellationToken: cancellationToken);
        return ids?.ToHashSet(StringComparer.OrdinalIgnoreCase) ?? [];
    }

    public async Task SaveAppliedJobAsync(string jobId, CancellationToken cancellationToken = default)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            var ids = await LoadAppliedJobIdsAsync(cancellationToken);
            ids.Add(jobId);
            await using var stream = File.Create(_filePath);
            await JsonSerializer.SerializeAsync(stream, ids.ToList(), cancellationToken: cancellationToken);
        }
        finally
        {
            _lock.Release();
        }
    }
}
