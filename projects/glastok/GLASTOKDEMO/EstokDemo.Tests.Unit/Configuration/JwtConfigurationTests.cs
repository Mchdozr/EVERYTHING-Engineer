using System.Text.Json;
using System.Text.RegularExpressions;
using FluentAssertions;
using Xunit;

namespace EstokDemo.Tests.Unit.Configuration;

public class JwtConfigurationTests
{
    private readonly string _projectRoot;

    public JwtConfigurationTests()
    {
        // Navigate up from test output directory (bin/Debug/net8.0) to project root (GLASTOKDEMO)
        var currentDir = Directory.GetCurrentDirectory();
        _projectRoot = Path.GetFullPath(Path.Combine(currentDir, "..", "..", "..", ".."));
    }

    [Fact]
    public void JwtAudience_ShouldBeConsistent_AcrossAllConfigFiles()
    {
        // Arrange
        var appsettingsPath = Path.Combine(_projectRoot, "EstokDemo.API", "appsettings.json");
        var dockerComposePath = Path.Combine(_projectRoot, "docker-compose.yml");

        // Act
        var appsettingsContent = File.ReadAllText(appsettingsPath);
        var appsettingsJson = JsonDocument.Parse(appsettingsContent);
        var appsettingsAudience = appsettingsJson.RootElement
            .GetProperty("JwtSettings")
            .GetProperty("Audience")
            .GetString();

        var dockerComposeContent = File.ReadAllText(dockerComposePath);
        // docker-compose: YAML "JwtSettings__Audience: value" veya env "KEY=value"
        var dockerAudienceMatch = Regex.Match(
            dockerComposeContent,
            @"JwtSettings__Audience:\s*(\S+)|JwtSettings__Audience=(\S+)");

        // Assert
        appsettingsAudience.Should().NotBeNullOrEmpty();
        dockerAudienceMatch.Success.Should().BeTrue("docker-compose.yml should contain JwtSettings__Audience");

        var dockerAudience = !string.IsNullOrEmpty(dockerAudienceMatch.Groups[1].Value)
            ? dockerAudienceMatch.Groups[1].Value
            : dockerAudienceMatch.Groups[2].Value;
        dockerAudience.Should().Be(appsettingsAudience,
            "JWT Audience in docker-compose.yml should match appsettings.json");
    }

    [Fact]
    public void JwtIssuer_ShouldBeConsistent_AcrossAllConfigFiles()
    {
        // Arrange
        var appsettingsPath = Path.Combine(_projectRoot, "EstokDemo.API", "appsettings.json");
        var dockerComposePath = Path.Combine(_projectRoot, "docker-compose.yml");

        // Act
        var appsettingsContent = File.ReadAllText(appsettingsPath);
        var appsettingsJson = JsonDocument.Parse(appsettingsContent);
        var appsettingsIssuer = appsettingsJson.RootElement
            .GetProperty("JwtSettings")
            .GetProperty("Issuer")
            .GetString();

        var dockerComposeContent = File.ReadAllText(dockerComposePath);
        var dockerIssuerMatch = Regex.Match(
            dockerComposeContent,
            @"JwtSettings__Issuer:\s*(\S+)|JwtSettings__Issuer=(\S+)");

        // Assert
        appsettingsIssuer.Should().NotBeNullOrEmpty();
        dockerIssuerMatch.Success.Should().BeTrue("docker-compose.yml should contain JwtSettings__Issuer");

        var dockerIssuer = !string.IsNullOrEmpty(dockerIssuerMatch.Groups[1].Value)
            ? dockerIssuerMatch.Groups[1].Value
            : dockerIssuerMatch.Groups[2].Value;
        dockerIssuer.Should().Be(appsettingsIssuer,
            "JWT Issuer in docker-compose.yml should match appsettings.json");
    }

    [Fact]
    public void JwtSettings_ShouldHaveRequiredProperties()
    {
        // Arrange
        var appsettingsPath = Path.Combine(_projectRoot, "EstokDemo.API", "appsettings.json");

        // Act
        var appsettingsContent = File.ReadAllText(appsettingsPath);
        var appsettingsJson = JsonDocument.Parse(appsettingsContent);

        // Assert
        appsettingsJson.RootElement.TryGetProperty("JwtSettings", out var jwtSettings).Should().BeTrue();
        jwtSettings.TryGetProperty("Issuer", out _).Should().BeTrue();
        jwtSettings.TryGetProperty("Audience", out _).Should().BeTrue();
        jwtSettings.TryGetProperty("ExpirationInMinutes", out _).Should().BeTrue();
    }
}
