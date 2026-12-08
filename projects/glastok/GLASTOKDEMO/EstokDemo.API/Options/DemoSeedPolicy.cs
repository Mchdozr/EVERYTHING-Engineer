namespace EstokDemo.API.Options;

/// <summary>
/// Demo verisi tohumlama kararı (OPS-16, ÜRN-02). Development'ta her zaman çalışır. Diğer ortamlarda
/// FORCE_DEMO_SEED / FORCE_DEMO_RESEED yalnızca kurulum açıkça demo olarak işaretlenmişse
/// (DEMO_INSTANCE=true) kabul edilir: RESEED tüm iş verisini siler, SEED ortak şifreli demo personel
/// hesapları açar. Müşteri kurulumunda bu anahtarlar unutulursa veri silinmesin diye açılış durur.
/// </summary>
public static class DemoSeedPolicy
{
    public const string DemoInstanceKey = "DEMO_INSTANCE";
    public const string ForceSeedKey = "FORCE_DEMO_SEED";
    public const string ForceReseedKey = "FORCE_DEMO_RESEED";

    public static bool ShouldSeed(string? environmentName, Func<string, string?> getEnvironmentVariable)
    {
        if (string.Equals(environmentName, "Development", StringComparison.OrdinalIgnoreCase))
            return true;

        var forced = IsTrue(getEnvironmentVariable(ForceSeedKey)) || IsTrue(getEnvironmentVariable(ForceReseedKey));
        if (!forced)
            return false;

        if (!IsTrue(getEnvironmentVariable(DemoInstanceKey)))
        {
            throw new InvalidOperationException(
                "FORCE_DEMO_SEED/FORCE_DEMO_RESEED yalnızca demo kurulumunda kullanılabilir " +
                "(RESEED tüm iş verisini siler). Bu bir demo sunucusuysa DEMO_INSTANCE=true verin; " +
                "değilse bu anahtarları .env ve compose dosyalarından kaldırın.");
        }

        return true;
    }

    private static bool IsTrue(string? value)
        => string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
}
