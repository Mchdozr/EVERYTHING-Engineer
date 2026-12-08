using LinkedInJobBot.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace LinkedInJobBot.LinkedIn;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddLinkedInAutomation(this IServiceCollection services)
    {
        services.AddSingleton<ILinkedInJobAutomation, LinkedInJobAutomation>();
        return services;
    }
}
