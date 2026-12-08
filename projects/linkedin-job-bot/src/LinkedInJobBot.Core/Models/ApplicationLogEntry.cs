namespace LinkedInJobBot.Core.Models;

public sealed class ApplicationLogEntry
{
    public string JobId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Company { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public ApplicationStatus Status { get; set; }
    public double MatchScore { get; set; }
    public string Message { get; set; } = string.Empty;
    public DateTime ProcessedAt { get; set; }
}

public sealed class DailyRunSummary
{
    public DateTime RunDate { get; set; }
    public int JobsFound { get; set; }
    public int Applied { get; set; }
    public int Skipped { get; set; }
    public int Failed { get; set; }
    public List<ApplicationLogEntry> Entries { get; set; } = [];
}
