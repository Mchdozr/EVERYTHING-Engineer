using System.Text.Json;
using System.Text.RegularExpressions;
using FluentAssertions;
using Xunit;

namespace EstokDemo.Tests.Unit.Configuration;

public class CorsConfigurationTests
{
    private readonly string _projectRoot;

    public CorsConfigurationTests()
    {
        // Navigate up from test output directory (bin/Debug/net8.0) to project root (GLASTOKDEMO)
        var currentDir = Directory.GetCurrentDirectory();
        _projectRoot = Path.GetFullPath(Path.Combine(currentDir, "..", "..", "..", ".."));
    }

    [Fact]
    public void CorsOptions_ShouldUseCorrectSectionName_InDockerCompose()
    {
        // Arrange
        var dockerComposePath = Path.Combine(_projectRoot, "docker-compose.yml");

        // Act
        var content = File.ReadAllText(dockerComposePath);

        // Assert - should use "Cors__" not "CorsSettings__"
        content.Should().Contain("Cors__AllowedOrigins",
            "docker-compose.yml should use 'Cors__' prefix to match CorsOptions.SectionName");
        content.Should().NotContain("CorsSettings__",
            "docker-compose.yml should not use 'CorsSettings__' prefix");
    }

    [Fact]
    public void CorsAllowedOrigins_ShouldNotContain_WildcardIPs()
    {
        // Arrange
        var appsettingsPath = Path.Combine(_projectRoot, "EstokDemo.API", "appsettings.json");

        // Act
        var content = File.ReadAllText(appsettingsPath);
        var json = JsonDocument.Parse(content);
        var corsSection = json.RootElement.GetProperty("Cors");
        var allowedOrigins = corsSection.GetProperty("AllowedOrigins");

        // Assert
        foreach (var origin in allowedOrigins.EnumerateArray())
        {
            var originValue = origin.GetString();
            originValue.Should().NotContain("0.0.0.0",
                "CORS allowed origins should not contain wildcard IP 0.0.0.0 for security reasons");
        }
    }

    [Fact]
    public void CorsConfiguration_ShouldExist_InAppsettings()
    {
        // Arrange
        var appsettingsPath = Path.Combine(_projectRoot, "EstokDemo.API", "appsettings.json");

        // Act
        var content = File.ReadAllText(appsettingsPath);
        var json = JsonDocument.Parse(content);

        // Assert
        json.RootElement.TryGetProperty("Cors", out var corsSection).Should().BeTrue(
            "appsettings.json should have a 'Cors' section");
        corsSection.TryGetProperty("AllowedOrigins", out _).Should().BeTrue();
    }
}
