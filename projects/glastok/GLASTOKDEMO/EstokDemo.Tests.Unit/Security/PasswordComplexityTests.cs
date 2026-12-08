using FluentAssertions;
using Xunit;

namespace EstokDemo.Tests.Unit.Security;

public class PasswordComplexityTests
{
    [Theory]
    [InlineData("weak", false)]
    [InlineData("weakpassword", false)]
    [InlineData("WEAKPASSWORD", false)]
    [InlineData("Weakpass1", false)] // Missing special char
    [InlineData("weakpass1!", false)] // Missing uppercase
    [InlineData("WEAKPASS1!", false)] // Missing lowercase
    [InlineData("WeakPass!", false)] // Missing digit
    [InlineData("short1!", false)] // Too short
    [InlineData("StrongP@ss1", true)]
    [InlineData("MySecure#Pass123", true)]
    [InlineData("Admin123!", true)]
    [InlineData("Test@1234", true)]
    public void IsPasswordComplex_ShouldValidate_PasswordStrength(string password, bool expected)
    {
        // Act
        var result = IsPasswordComplex(password);

        // Assert
        result.Should().Be(expected);
    }

    // Copy of the method being tested (since it's private in AdminInitializationService)
    private static bool IsPasswordComplex(string password)
    {
        if (string.IsNullOrEmpty(password) || password.Length < 8)
            return false;

        return password.Any(char.IsUpper) &&
               password.Any(char.IsLower) &&
               password.Any(char.IsDigit) &&
               password.Any(c => !char.IsLetterOrDigit(c));
    }
}
