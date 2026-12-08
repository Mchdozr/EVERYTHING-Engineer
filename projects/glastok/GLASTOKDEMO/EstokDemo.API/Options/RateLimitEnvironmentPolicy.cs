namespace EstokDemo.API.Options;

public static class RateLimitEnvironmentPolicy
{
    // Kullanıcı başına (GÜV-14). Gelişmiş Raporlar tek açılışta 4 rapor çağırıyor; 15/dk tek kullanıcıyı da kesiyordu.
    public static int GetReportPermitLimit(string? environmentName)
    {
        return Is(environmentName, "Development") ? 500 : 60;
    }

    public static int GetSearchPermitLimit(string? environmentName) => 30;

    public static int GetGlobalPermitLimit(string? environmentName) => 240;

    public static bool ShouldBypassCapacityLimiter(string? environmentName) =>
        Is(environmentName, "Performance");

    public static bool ShouldBypassGlobalLimiter(string? environmentName) =>
        Is(environmentName, "Development") || Is(environmentName, "Performance");

    private static bool Is(string? environmentName, string expected) =>
        string.Equals(environmentName, expected, StringComparison.OrdinalIgnoreCase);
}
