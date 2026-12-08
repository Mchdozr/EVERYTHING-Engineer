using System.Text.Json;
using LinkedInJobBot.Core.Models;

namespace LinkedInJobBot.Core.Services;

public interface IApplicationLogStore
{
    Task SaveRunAsync(DailyRunSummary summary, CancellationToken cancellationToken = default);
    Task<List<DailyRunSummary>> GetRecentRunsAsync(int count = 10, CancellationToken cancellationToken = default);
}

public sealed class ApplicationLogStore : IApplicationLogStore
{
    private readonly string _logsPath;

    public ApplicationLogStore(string logsPath)
    {
        _logsPath = logsPath;
        Directory.CreateDirectory(_logsPath);
    }

    public async Task SaveRunAsync(DailyRunSummary summary, CancellationToken cancellationToken = default)
    {
        var file = Path.Combine(_logsPath, $"run-{summary.RunDate:yyyy-MM-dd-HHmmss}.json");
        await using var stream = File.Create(file);
        await JsonSerializer.SerializeAsync(stream, summary, new JsonSerializerOptions { WriteIndented = true }, cancellationToken);
    }

    public async Task<List<DailyRunSummary>> GetRecentRunsAsync(int count = 10, CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(_logsPath))
        {
            return [];
        }

        var files = Directory.GetFiles(_logsPath, "run-*.json")
            .OrderByDescending(File.GetCreationTime)
            .Take(count);

        var results = new List<DailyRunSummary>();
        foreach (var file in files)
        {
            await using var stream = File.OpenRead(file);
            var summary = await JsonSerializer.DeserializeAsync<DailyRunSummary>(stream, cancellationToken: cancellationToken);
            if (summary is not null)
            {
                results.Add(summary);
            }
        }

        return results;
    }
}
