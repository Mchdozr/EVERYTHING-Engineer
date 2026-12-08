using Xunit;

namespace EstokDemo.Tests.Unit.Security;

/// <summary>
/// Tests to ensure secrets are not exposed in configuration files
/// </summary>
public class SecretsExposureTests
{
    [Fact]
    public void DockerCompose_ShouldNotContain_HardcodedPasswords()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var dockerComposePath = Path.Combine(projectRoot, "docker-compose.yml");

        if (!File.Exists(dockerComposePath))
        {
            // Skip if file doesn't exist (running in CI without docker-compose)
            return;
        }

        var content = File.ReadAllText(dockerComposePath);

        // Act & Assert - Check for common hardcoded password patterns
        // These specific passwords should NOT appear
        Assert.DoesNotContain("EstokDemo123!", content);
        Assert.DoesNotContain("Admin123!", content);
        Assert.DoesNotContain("ThisIsASecureSecretKeyForJWTTokenGeneration123!", content);

        // Should use environment variable references instead
        Assert.Contains("${SA_PASSWORD}", content);
        Assert.Contains("${JWT_SECRET_KEY}", content);
        Assert.Contains("${ADMIN_PASSWORD}", content);
    }

    [Fact]
    public void EnvExample_ShouldExist()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var envExamplePath = Path.Combine(projectRoot, ".env.example");

        // Act & Assert
        Assert.True(File.Exists(envExamplePath), ".env.example file should exist");
    }

    [Fact]
    public void EnvFile_ShouldBeGitIgnored()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var gitignorePath = Path.Combine(projectRoot, ".gitignore");

        if (!File.Exists(gitignorePath))
        {
            // Skip if gitignore doesn't exist
            return;
        }

        var content = File.ReadAllText(gitignorePath);

        // Act & Assert
        Assert.Contains(".env", content);
    }

    private static string FindProjectRoot()
    {
        var directory = Directory.GetCurrentDirectory();
        while (directory != null)
        {
            if (File.Exists(Path.Combine(directory, "docker-compose.yml")) ||
                File.Exists(Path.Combine(directory, "EstokDemo.sln")))
            {
                return directory;
            }
            directory = Directory.GetParent(directory)?.FullName;
        }

        // Fallback to current directory
        return Directory.GetCurrentDirectory();
    }
}
