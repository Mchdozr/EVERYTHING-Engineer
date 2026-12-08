using LinkedInJobBot.Core;
using LinkedInJobBot.Core.Configuration;
using LinkedInJobBot.Core.Services;
using LinkedInJobBot.LinkedIn;
using LinkedInJobBot.Worker;

var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory
});
var contentRoot = builder.Environment.ContentRootPath;

var isSelfTest = args.Contains("selftest", StringComparer.OrdinalIgnoreCase);
var isLangFix = args.Contains("langfix", StringComparer.OrdinalIgnoreCase);
var isLiveCheck = args.Contains("livecheck", StringComparer.OrdinalIgnoreCase);

builder.Services.Configure<JobBotOptions>(builder.Configuration.GetSection(JobBotOptions.SectionName));

if (isSelfTest)
{
    // Güvenli tanılama: form son adıma kadar doldurulur, gerçek submit YAPILMAZ.
    builder.Services.PostConfigure<JobBotOptions>(o =>
    {
        o.DryRun = false;
        o.StopBeforeSubmit = true;
        o.RunOnStartup = false;
        o.MaxApplicationsPerDay = 1;
        o.DelayBetweenSearchesMs = 800;
        o.DelayBetweenApplicationsMs = 1500;
        o.SearchKeywords = ["Backend Developer .NET"];
        o.SearchPages = 1;
        o.RequiredKeywords = [];
        o.AppliedJobsPath = Path.Combine(Path.GetTempPath(), "LinkedInJobBot", $"selftest-{Environment.ProcessId}.json");
    });
}

if (isLiveCheck)
{
    builder.Services.PostConfigure<JobBotOptions>(o =>
    {
        o.DryRun = false;
        o.StopBeforeSubmit = false;
        o.RunOnStartup = false;
        o.MaxApplicationsPerDay = 1;
        o.DelayBetweenSearchesMs = 800;
        o.DelayBetweenApplicationsMs = 1500;
        o.SearchKeywords =
        [
            "Junior .NET Developer",
            ".NET Core Developer",
            "C# Software Developer",
            "Blazor Developer"
        ];
        o.SearchPages = 3;
        o.JobAgeSeconds = 2592000;
    });
}

builder.Services.AddJobBotCore(contentRoot);
builder.Services.AddLinkedInAutomation();

if (!isSelfTest && !isLangFix && !isLiveCheck)
{
    builder.Services.AddHostedService<DailyJobWorker>();
}

var host = builder.Build();

if (isLangFix)
{
    var logger = host.Services.GetRequiredService<ILogger<Program>>();
    logger.LogInformation("=== LANGFIX: arayüz dili İngilizce'ye çevriliyor ===");
    var linkedIn = host.Services.GetRequiredService<LinkedInJobBot.Core.Services.ILinkedInJobAutomation>();
    await linkedIn.EnsureLoggedInAsync();
    await linkedIn.ForceInterfaceLanguageAsync();
    logger.LogInformation("=== LANGFIX BİTTİ (30 sn tarayıcı açık kalacak) ===");
    await Task.Delay(30000);
    return;
}

if (isSelfTest)
{
    var logger = host.Services.GetRequiredService<ILogger<Program>>();
    logger.LogInformation("=== SELFTEST BAŞLADI (gerçek başvuru yapılmayacak) ===");
    var orchestrator = host.Services.GetRequiredService<IJobApplicationOrchestrator>();
    var summary = await orchestrator.RunDailyRunAsync();
    logger.LogInformation("=== SELFTEST BİTTİ → Bulunan: {Found}, Modal açıldı: {Applied}, Atlanan: {Skipped}, Hata: {Failed} ===",
        summary.JobsFound, summary.Applied, summary.Skipped, summary.Failed);
    return;
}

if (isLiveCheck)
{
    var logger = host.Services.GetRequiredService<ILogger<Program>>();
    logger.LogInformation("=== LIVECHECK BAŞLADI (en fazla 1 gerçek başvuru) ===");
    var orchestrator = host.Services.GetRequiredService<IJobApplicationOrchestrator>();
    var summary = await orchestrator.RunDailyRunAsync();
    logger.LogInformation(
        "=== LIVECHECK BİTTİ → Bulunan: {Found}, Başvuru: {Applied}, Atlanan: {Skipped}, Hata: {Failed} ===",
        summary.JobsFound, summary.Applied, summary.Skipped, summary.Failed);
    Environment.ExitCode = summary.Applied == 1 && summary.Failed == 0 ? 0 : 1;
    return;
}

host.Run();

public partial class Program;
