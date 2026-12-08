using EstokDemo.Shared.Security;
using FluentAssertions;
using Xunit;

namespace EstokDemo.Tests.Unit.Security;

/// <summary>
/// Batch 6 fix#3 — istemci UI doğrulaması artık paylaşılan EstokDemo.Shared.Security.PasswordPolicy'ye
/// dayanıyor (SettingsProfile + UserManagement reset drawer). Bu test, UI'ın güvendiği kontratı
/// kilitler ve API kopyasıyla (PasswordComplexityTests) aynı algoritmayı doğrular.
/// </summary>
public class SharedPasswordPolicyTests
{
    [Theory]
    [InlineData("short1!", false)]      // 7 karakter — çok kısa
    [InlineData("abcdefg1", false)]     // büyük harf + özel karakter yok
    [InlineData("ABCDEFG1!", false)]    // küçük harf yok
    [InlineData("Abcdefgh!", false)]    // rakam yok
    [InlineData("Abcdefgh1", false)]    // özel karakter yok
    [InlineData("StrongP@ss1", true)]   // tam karmaşıklık
    [InlineData("MySecure#Pass123", true)]
    public void IsComplex_ShouldMatchSharedPolicyContract(string password, bool expected)
    {
        PasswordPolicy.IsComplex(password).Should().Be(expected);
    }

    [Fact]
    public void IsComplex_NullOrEmpty_ReturnsFalse()
    {
        PasswordPolicy.IsComplex(null).Should().BeFalse();
        PasswordPolicy.IsComplex(string.Empty).Should().BeFalse();
    }

    [Fact]
    public void MinimumLength_IsEight()
    {
        PasswordPolicy.MinimumLength.Should().Be(8);
    }
}
