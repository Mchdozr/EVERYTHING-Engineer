using LinkedInJobBot.Core.Models;
using UglyToad.PdfPig;

namespace LinkedInJobBot.Core.Services;

public interface ICvProfileService
{
    Task<CandidateProfile> LoadProfileAsync(string cvPath, CancellationToken cancellationToken = default);
}

public sealed class CvProfileService : ICvProfileService
{
    private static readonly string[] KnownSkills =
    [
        ".net", "c#", "blazor", "asp.net", "entity framework", "ef core", "linq",
        "rest", "api", "microservice", "javascript", "html", "css", "flutter",
        "java", "kotlin", "typescript", "git", "postman", "wordpress", "jwt",
        "sql", "mvc", "full stack", "backend", "frontend"
    ];

    public async Task<CandidateProfile> LoadProfileAsync(string cvPath, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(cvPath))
        {
            throw new FileNotFoundException($"CV dosyası bulunamadı: {cvPath}");
        }

        var text = await Task.Run(() => ExtractText(cvPath), cancellationToken);
        var normalized = text.ToLowerInvariant();

        var profile = new CandidateProfile
        {
            FullName = ExtractName(text),
            Email = ExtractEmail(text),
            Phone = ExtractPhone(text),
            LinkedInUrl = ExtractLinkedIn(text),
            Summary = ExtractSummary(text),
            RawCvText = text,
            Skills = KnownSkills.Where(s => normalized.Contains(s, StringComparison.Ordinal)).Distinct().ToList(),
            JobTitles =
            [
                ".NET Developer",
                "Blazor Developer",
                "Full Stack Developer",
                "Backend Developer",
                "Software Developer"
            ],
            SearchKeywords =
            [
                ".NET Developer",
                "Blazor Developer",
                "Full Stack Developer C#",
                "Backend Developer .NET"
            ]
        };

        return profile;
    }

    private static string ExtractText(string path)
    {
        using var document = PdfDocument.Open(path);
        return string.Join('\n', document.GetPages().Select(p => p.Text));
    }

    private static string ExtractName(string text)
    {
        var firstLine = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault() ?? "Candidate";
        return firstLine.Length > 60 ? "Mucahid Ozer" : firstLine;
    }

    private static string ExtractEmail(string text)
    {
        var match = System.Text.RegularExpressions.Regex.Match(text, @"[\w.+-]+@[\w.-]+\.\w+");
        return match.Success ? match.Value : string.Empty;
    }

    private static string ExtractPhone(string text)
    {
        var labeledMatch = System.Text.RegularExpressions.Regex.Match(
            text,
            @"(?:phone|mobile|telefon|tel)\s*:\s*(?<phone>\+?\d[\d\s()-]{8,}\d)",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (labeledMatch.Success)
        {
            return labeledMatch.Groups["phone"].Value.Trim();
        }

        var candidates = System.Text.RegularExpressions.Regex.Matches(text, @"\+?\d[\d\s()-]{8,}\d");
        return candidates
            .Select(match => match.Value.Trim())
            .FirstOrDefault(value => value.Count(char.IsDigit) >= 10) ?? string.Empty;
    }

    private static string ExtractLinkedIn(string text)
    {
        var match = System.Text.RegularExpressions.Regex.Match(text, @"linkedin\.com/in/[\w\-]+", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return match.Success ? $"https://www.{match.Value}" : string.Empty;
    }

    private static string ExtractSummary(string text)
    {
        const string marker = "PROFESSIONAL SUMMARY";
        var idx = text.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (idx < 0)
        {
            return text.Length > 500 ? text[..500] : text;
        }

        var slice = text[(idx + marker.Length)..].Trim();
        var end = slice.IndexOf("WORK EXPERIENCE", StringComparison.OrdinalIgnoreCase);
        return end > 0 ? slice[..end].Trim() : slice[..Math.Min(500, slice.Length)].Trim();
    }
}
