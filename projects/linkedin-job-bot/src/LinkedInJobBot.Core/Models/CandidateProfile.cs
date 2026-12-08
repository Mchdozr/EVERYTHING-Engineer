namespace LinkedInJobBot.Core.Models;

public sealed class CandidateProfile
{
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string LinkedInUrl { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public List<string> Skills { get; set; } = [];
    public List<string> JobTitles { get; set; } = [];
    public List<string> SearchKeywords { get; set; } = [];
    public string RawCvText { get; set; } = string.Empty;
}
