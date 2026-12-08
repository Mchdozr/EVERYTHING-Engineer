namespace LinkedInJobBot.Core.Configuration;

public sealed class JobBotOptions
{
    public const string SectionName = "JobBot";

    public string CvPath { get; set; } = @"C:\Users\kacma\OneDrive\Masaüstü\CV\Mucahid-Ozer-CV(ENG).pdf";
    public string Location { get; set; } = "Turkey";
    public string GeoId { get; set; } = "102105699";
    public int MaxApplicationsPerDay { get; set; } = 25;
    public double MinMatchScore { get; set; } = 0.35;
    public bool ApplyWithoutMatchScore { get; set; } = true;
    public string LinkedInLocale { get; set; } = "en_US";
    public bool DryRun { get; set; } = true;
    public bool StopBeforeSubmit { get; set; } = false;
    public bool EasyApplyOnly { get; set; } = true;
    public string EnglishProficiency { get; set; } = "Professional working proficiency";
    public decimal Gpa { get; set; } = 3.15m;
    public int YearsOfExperience { get; set; } = 3;
    public int ExpectedMonthlyNetSalary { get; set; } = 90000;
    public string RunTimeUtc { get; set; } = "06:00";
    public bool RunOnStartup { get; set; } = true;
    public int DelayBetweenApplicationsMs { get; set; } = 8000;
    public int DelayBetweenSearchesMs { get; set; } = 3000;
    public int SearchPages { get; set; } = 3;
    public int JobAgeSeconds { get; set; } = 2592000;
    public string BrowserDataPath { get; set; } = "data/browser-profile";
    public string AppliedJobsPath { get; set; } = "data/applied-jobs.json";
    public string LogsPath { get; set; } = "data/logs";
    public List<string> SearchKeywords { get; set; } = [];
    public List<string> ExcludeKeywords { get; set; } = [];
    public List<string> RequiredKeywords { get; set; } =
    [
        ".NET", "C#", "Blazor", "ASP.NET"
    ];
    public List<string> PreferredSkills { get; set; } =
    [
        ".NET", "C#", "Blazor", "ASP.NET", "Entity Framework", "EF Core",
        "REST", "API", "Microservice", "SQL", "JavaScript", "Git"
    ];
}
