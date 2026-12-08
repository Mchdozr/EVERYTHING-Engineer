using System.Text;
using EstokDemo.Shared.Helpers;
using FluentAssertions;
using Xunit;

namespace EstokDemo.Tests.Unit.Helpers;

public class JwtPayloadUtilityTests
{
    [Fact]
    public void GetExpiryUtc_ReturnsNull_ForNullOrInvalid()
    {
        JwtPayloadUtility.GetExpiryUtc(null).Should().BeNull();
        JwtPayloadUtility.GetExpiryUtc("").Should().BeNull();
        JwtPayloadUtility.GetExpiryUtc("not-a-jwt").Should().BeNull();
    }

    [Fact]
    public void GetExpiryUtc_DecodesExpFromPayload()
    {
        var payloadJson = """{"exp":1700000000}""";
        var payloadB64 = Base64UrlEncode(payloadJson);
        var jwt = $"e30.{payloadB64}.sig";
        var exp = JwtPayloadUtility.GetExpiryUtc(jwt);
        exp.Should().Be(DateTimeOffset.FromUnixTimeSeconds(1700000000));
    }

    private static string Base64UrlEncode(string s)
    {
        var bytes = Encoding.UTF8.GetBytes(s);
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
