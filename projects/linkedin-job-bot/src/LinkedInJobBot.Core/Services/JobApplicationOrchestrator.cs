using LinkedInJobBot.Core.Configuration;
using LinkedInJobBot.Core.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LinkedInJobBot.Core.Services;

public interface ILinkedInJobAutomation
{
    Task EnsureLoggedInAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<JobListing>> SearchJobsAsync(string keyword, CancellationToken cancellationToken = default);
    Task EnrichJobDetailsAsync(JobListing job, CancellationToken cancellationToken = default);
    Task<JobApplicationResult> ApplyToJobAsync(
        JobListing job,
        CandidateProfile profile,
        string cvPath,
        bool dryRun,
        CancellationToken cancellationToken = default);
    Task ForceInterfaceLanguageAsync(CancellationToken cancellationToken = default);
}

public interface IJobApplicationOrchestrator
{
    Task<DailyRunSummary> RunDailyRunAsync(CancellationToken cancellationToken = default);
}

public sealed class JobApplicationOrchestrator : IJobApplicationOrchestrator
{
    private readonly ILinkedInJobAutomation _linkedIn;
    private readonly ICvProfileService _cvProfileService;
    private readonly IJobMatcher _jobMatcher;
    private readonly IAppliedJobsStore _appliedJobsStore;
    private readonly IApplicationLogStore _logStore;
    private readonly JobBotOptions _options;
    private readonly ILogger<JobApplicationOrchestrator> _logger;

    public JobApplicationOrchestrator(
        ILinkedInJobAutomation linkedIn,
        ICvProfileService cvProfileService,
        IJobMatcher jobMatcher,
        IAppliedJobsStore appliedJobsStore,
        IApplicationLogStore logStore,
        IOptions<JobBotOptions> options,
        ILogger<JobApplicationOrchestrator> logger)
    {
        _linkedIn = linkedIn;
        _cvProfileService = cvProfileService;
        _jobMatcher = jobMatcher;
        _appliedJobsStore = appliedJobsStore;
        _logStore = logStore;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<DailyRunSummary> RunDailyRunAsync(CancellationToken cancellationToken = default)
    {
        var summary = new DailyRunSummary { RunDate = DateTime.UtcNow };
        var profile = await _cvProfileService.LoadProfileAsync(_options.CvPath, cancellationToken);
        var appliedIds = await _appliedJobsStore.LoadAppliedJobIdsAsync(cancellationToken);
        var allJobs = new Dictionary<string, JobListing>(StringComparer.OrdinalIgnoreCase);

        await _linkedIn.EnsureLoggedInAsync(cancellationToken);

        _logger.LogInformation("Arama basliyor ({Count} anahtar kelime)...", _options.SearchKeywords.Count);

        foreach (var keyword in _options.SearchKeywords)
        {
            _logger.LogInformation("İlan aranıyor: {Keyword}", keyword);
            var jobs = await _linkedIn.SearchJobsAsync(keyword, cancellationToken);
            _logger.LogInformation("{Keyword} → {Count} ilan bulundu", keyword, jobs.Count);

            foreach (var job in jobs)
            {
                job.MatchScore = _jobMatcher.CalculateMatchScore(job, profile, _options);
                allJobs[job.Id] = job;
            }

            await Task.Delay(_options.DelayBetweenSearchesMs, cancellationToken);
        }

        summary.JobsFound = allJobs.Count;
        _logger.LogInformation("=== ARAMA BITTI | Toplam benzersiz ilan: {Count} ===", allJobs.Count);

        var jobsToEnrich = allJobs.Values
            .Where(job => !ContainsExcludedKeyword(job.Title, _options.ExcludeKeywords))
            .Where(job => !ContainsClearlyDifferentStack(job.Title))
            .OrderByDescending(job => job.MatchScore)
            .Take(15)
            .ToList();
        foreach (var job in jobsToEnrich)
        {
            await _linkedIn.EnrichJobDetailsAsync(job, cancellationToken);
            job.MatchScore = _jobMatcher.CalculateMatchScore(job, profile, _options);
        }

        var candidates = allJobs.Values
            .Where(j => _options.ApplyWithoutMatchScore || j.MatchScore >= _options.MinMatchScore)
            .Where(j => !_jobMatcher.ShouldExclude(j, _options))
            .Where(j => !_options.EasyApplyOnly || j.IsEasyApply)
            .OrderByDescending(j => j.MatchScore)
            .Take(_options.MaxApplicationsPerDay)
            .ToList();

        _logger.LogInformation(
            "Başvuru adayları: {Count} (min skor: {MinScore}, DryRun: {DryRun})",
            candidates.Count, _options.MinMatchScore, _options.DryRun);

        if (candidates.Count == 0 && allJobs.Count > 0)
        {
            var top = allJobs.Values.OrderByDescending(j => j.MatchScore).Take(3);
            foreach (var job in top)
            {
                _logger.LogWarning("Düşük skor: {Title} @ {Company} → {Score:P0}", job.Title, job.Company, job.MatchScore);
            }
        }

        var appliedCount = 0;
        foreach (var job in candidates)
        {
            if (appliedIds.Contains(job.Id))
            {
                AddEntry(summary, job, ApplicationStatus.SkippedAlreadyApplied, "Daha önce başvurulmuş");
                summary.Skipped++;
                continue;
            }

            if (appliedCount >= _options.MaxApplicationsPerDay)
            {
                break;
            }

            _logger.LogInformation("Başvuruluyor: {Title} @ {Company} (skor: {Score:P0})", job.Title, job.Company, job.MatchScore);
            var result = await _linkedIn.ApplyToJobAsync(job, profile, _options.CvPath, _options.DryRun, cancellationToken);
            _logger.LogInformation("Sonuç: {Status} — {Message}", result.Status, result.Message);
            AddEntry(summary, job, result.Status, result.Message);

            switch (result.Status)
            {
                case ApplicationStatus.Applied:
                    await _appliedJobsStore.SaveAppliedJobAsync(job.Id, cancellationToken);
                    summary.Applied++;
                    appliedCount++;
                    break;
                case ApplicationStatus.DryRun:
                    summary.Applied++;
                    appliedCount++;
                    break;
                case ApplicationStatus.SkippedExternalApply:
                case ApplicationStatus.SkippedLowMatch:
                    summary.Skipped++;
                    break;
                default:
                    summary.Failed++;
                    break;
            }

            await Task.Delay(_options.DelayBetweenApplicationsMs, cancellationToken);
        }

        await _logStore.SaveRunAsync(summary, cancellationToken);
        _logger.LogInformation("Günlük tarama bitti. Bulunan: {Found}, Başvuru: {Applied}", summary.JobsFound, summary.Applied);
        return summary;
    }

    private static bool ContainsExcludedKeyword(string text, IEnumerable<string> keywords) =>
        keywords.Any(keyword => text.Contains(keyword, StringComparison.OrdinalIgnoreCase));

    private static bool ContainsClearlyDifferentStack(string title)
    {
        string[] differentStacks =
        [
            "Java ", "React", "Next.js", "Flutter", "Android", "iOS", "Mobile",
            "Frontend", "Front-End", "AI Engineer", "Data Engineer", "Embedded"
        ];
        return differentStacks.Any(stack => title.Contains(stack, StringComparison.OrdinalIgnoreCase));
    }

    private static void AddEntry(DailyRunSummary summary, JobListing job, ApplicationStatus status, string message)
    {
        summary.Entries.Add(new ApplicationLogEntry
        {
            JobId = job.Id,
            Title = job.Title,
            Company = job.Company,
            Url = job.Url,
            Status = status,
            MatchScore = job.MatchScore,
            Message = message,
            ProcessedAt = DateTime.UtcNow
        });
    }
}
