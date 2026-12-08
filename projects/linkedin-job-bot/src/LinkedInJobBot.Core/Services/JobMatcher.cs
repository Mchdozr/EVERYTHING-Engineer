using LinkedInJobBot.Core.Configuration;
using LinkedInJobBot.Core.Models;

namespace LinkedInJobBot.Core.Services;

public interface IJobMatcher
{
    double CalculateMatchScore(JobListing job, CandidateProfile profile, JobBotOptions options);
    bool ShouldExclude(JobListing job, JobBotOptions options);
}

public sealed class JobMatcher : IJobMatcher
{
    public double CalculateMatchScore(JobListing job, CandidateProfile profile, JobBotOptions options)
    {
        var haystack = $"{job.Title} {job.Company} {job.Description}".ToLowerInvariant();
        var skills = profile.Skills.Concat(options.PreferredSkills).Distinct(StringComparer.OrdinalIgnoreCase);
        var matched = skills.Count(skill => haystack.Contains(skill.ToLowerInvariant(), StringComparison.Ordinal));
        var skillScore = skills.Any() ? (double)matched / skills.Count() : 0;

        var titleScore = profile.JobTitles.Any(title =>
            haystack.Contains(title.Split(' ')[0].ToLowerInvariant(), StringComparison.Ordinal)) ? 0.35 : 0;

        var keywordScore = options.SearchKeywords.Any(k =>
            haystack.Contains(k.ToLowerInvariant(), StringComparison.Ordinal) ||
            k.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Any(w => w.Length > 2 && haystack.Contains(w.ToLowerInvariant(), StringComparison.Ordinal)))
            ? 0.35 : 0;

        var roleScore = haystack.Contains("developer", StringComparison.Ordinal) ||
                        haystack.Contains("engineer", StringComparison.Ordinal) ||
                        haystack.Contains("yazılım", StringComparison.Ordinal) ||
                        haystack.Contains(".net", StringComparison.Ordinal) ||
                        haystack.Contains("blazor", StringComparison.Ordinal)
            ? 0.2 : 0;

        return Math.Min(1.0, skillScore * 0.4 + titleScore + keywordScore + roleScore);
    }

    public bool ShouldExclude(JobListing job, JobBotOptions options)
    {
        var text = $"{job.Title} {job.Description}".ToLowerInvariant();
        var hasExcludedKeyword = options.ExcludeKeywords.Any(
            keyword => text.Contains(keyword.ToLowerInvariant(), StringComparison.Ordinal));
        var hasRequiredKeyword = options.RequiredKeywords.Count == 0 ||
                                 options.RequiredKeywords.Any(
                                     keyword => text.Contains(keyword.ToLowerInvariant(), StringComparison.Ordinal));

        return hasExcludedKeyword || !hasRequiredKeyword;
    }
}
