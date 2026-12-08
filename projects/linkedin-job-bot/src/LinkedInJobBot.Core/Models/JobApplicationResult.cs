namespace LinkedInJobBot.Core.Models;

public enum ApplicationStatus
{
    Applied,
    SkippedLowMatch,
    SkippedAlreadyApplied,
    SkippedExternalApply,
    Failed,
    DryRun
}

public sealed class JobApplicationResult
{
    public JobListing Job { get; set; } = new();
    public ApplicationStatus Status { get; set; }
    public string Message { get; set; } = string.Empty;
    public DateTime ProcessedAt { get; set; } = DateTime.UtcNow;
}
