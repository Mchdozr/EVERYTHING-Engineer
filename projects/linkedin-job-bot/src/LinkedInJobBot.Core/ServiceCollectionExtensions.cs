using LinkedInJobBot.Core.Configuration;
using LinkedInJobBot.Core.Models;
using LinkedInJobBot.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace LinkedInJobBot.Core;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddJobBotCore(this IServiceCollection services, string contentRoot)
    {
        services.AddSingleton(sp =>
        {
            var options = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<JobBotOptions>>().Value;
            var appliedPath = Path.IsPathRooted(options.AppliedJobsPath)
                ? options.AppliedJobsPath
                : Path.Combine(contentRoot, options.AppliedJobsPath);
            return new AppliedJobsStore(appliedPath) as IAppliedJobsStore;
        });

        services.AddSingleton<IApplicationLogStore>(sp =>
        {
            var options = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<JobBotOptions>>().Value;
            var logsPath = Path.IsPathRooted(options.LogsPath)
                ? options.LogsPath
                : Path.Combine(contentRoot, options.LogsPath);
            return new ApplicationLogStore(logsPath);
        });

        services.AddSingleton<ICvProfileService, CvProfileService>();
        services.AddSingleton<IJobMatcher, JobMatcher>();
        services.AddSingleton<IJobApplicationOrchestrator, JobApplicationOrchestrator>();

        return services;
    }
}
