using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace EstokDemo.API.Configuration;

public static class EfCoreWarningPolicy
{
    private static readonly string[] RegressionEnvironments =
    [
        "Development",
        "Performance",
        "Test"
    ];

    public static void Configure(
        DbContextOptionsBuilder options,
        string environmentName)
    {
        options.ConfigureWarnings(warnings =>
        {
            if (RegressionEnvironments.Contains(environmentName, StringComparer.OrdinalIgnoreCase))
            {
                warnings.Throw(RelationalEventId.MultipleCollectionIncludeWarning);
                return;
            }

            warnings.Log(RelationalEventId.MultipleCollectionIncludeWarning);
        });
    }
}
