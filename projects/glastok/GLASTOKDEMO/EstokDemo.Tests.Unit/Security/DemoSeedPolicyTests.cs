using EstokDemo.API.Options;
using Xunit;

namespace EstokDemo.Tests.Unit.Security;

/// <summary>
/// OPS-16 / ÜRN-02 — demo verisi anahtarları müşteri kurulumunda iş verisini silemesin.
/// </summary>
public sealed class DemoSeedPolicyTests
{
    private static Func<string, string?> Env(params (string Key, string Value)[] values)
    {
        var map = values.ToDictionary(v => v.Key, v => (string?)v.Value);
        return key => map.TryGetValue(key, out var value) ? value : null;
    }

    [Fact]
    public void Development_AlwaysSeeds()
    {
        Assert.True(DemoSeedPolicy.ShouldSeed("Development", Env()));
    }

    [Fact]
    public void Production_WithoutSwitches_DoesNotSeed()
    {
        Assert.False(DemoSeedPolicy.ShouldSeed("Production", Env()));
        Assert.False(DemoSeedPolicy.ShouldSeed("Production", Env((DemoSeedPolicy.DemoInstanceKey, "true"))));
    }

    [Theory]
    [InlineData(DemoSeedPolicy.ForceSeedKey)]
    [InlineData(DemoSeedPolicy.ForceReseedKey)]
    public void Production_ForceSwitchWithoutDemoInstance_FailsStartup(string key)
    {
        Assert.Throws<InvalidOperationException>(() => DemoSeedPolicy.ShouldSeed("Production", Env((key, "true"))));
    }

    [Fact]
    public void DemoInstance_WithForceSwitch_Seeds()
    {
        Assert.True(DemoSeedPolicy.ShouldSeed("Production",
            Env((DemoSeedPolicy.DemoInstanceKey, "true"), (DemoSeedPolicy.ForceReseedKey, "true"))));
    }

    [Fact]
    public void CustomerArtifacts_HaveNoDemoSwitchesOrPublicTestFiles()
    {
        var root = FindSolutionRoot();
        var compose = File.ReadAllText(Path.Combine(root, "docker-compose.prod.yml"));

        Assert.DoesNotContain("FORCE_DEMO_RESEED:", compose);
        Assert.DoesNotContain("FORCE_DEMO_SEED:", compose);
        Assert.Empty(Directory.GetFiles(Path.Combine(root, "EstokDemo.Blazor", "wwwroot"), "*.pdf", SearchOption.AllDirectories));
        Assert.Contains("CONFIRM_DESTROY_DB", File.ReadAllText(Path.Combine(root, "scripts", "plesk-recover.sh")));
    }

    private static string FindSolutionRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "EstokDemo.API")))
                return directory.FullName;
            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Solution root not found.");
    }
}
