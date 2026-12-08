namespace LinkedInJobBot.Core.Models;

public sealed class JobListing
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Company { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public bool IsEasyApply { get; set; }
    public double MatchScore { get; set; }
    public DateTime FoundAt { get; set; } = DateTime.UtcNow;
}
