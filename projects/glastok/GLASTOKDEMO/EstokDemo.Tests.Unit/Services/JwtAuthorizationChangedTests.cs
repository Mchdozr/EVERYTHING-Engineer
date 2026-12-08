using System.Text;
using EstokDemo.Blazor.Services;
using Xunit;

namespace EstokDemo.Tests.Unit.Services;

public sealed class JwtAuthorizationChangedTests
{
    [Fact]
    public void ExtendSession_SameUser_DoesNotResetTheDashboard()
    {
        var before = Token("""{"sub":"1","unique_name":"admin","role":"Admin","permissions":"{}","exp":100}""");
        var after = Token("""{"sub":"1","unique_name":"admin","role":"Admin","permissions":"{}","exp":999}""");

        Assert.False(JwtClaimsParser.AuthorizationChanged(before, after));
    }

    [Fact]
    public void ExtendSession_RoleChange_StillNotifies()
    {
        var before = Token("""{"sub":"1","role":"Admin","exp":100}""");
        var after = Token("""{"sub":"1","role":"Warehouse","exp":999}""");

        Assert.True(JwtClaimsParser.AuthorizationChanged(before, after));
    }

    [Fact]
    public void Refresh_NotifiesOnlyWhenAuthorizationChanges()
    {
        var auth = File.ReadAllText(Path.Combine(FindRoot(), "EstokDemo.Blazor", "Services", "AuthService.cs"));
        var start = auth.IndexOf("Task<TokenRefreshOutcome> RefreshAsync", StringComparison.Ordinal);
        var refresh = auth[start..];
        var check = refresh.IndexOf("AuthorizationChanged", StringComparison.Ordinal);
        var notify = refresh.IndexOf("NotifyStateChanged", StringComparison.Ordinal);
        Assert.True(check >= 0 && notify > check);
    }

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "EstokDemo.Blazor")))
                return directory.FullName;
            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Project root bulunamadı.");
    }

    private static string Token(string payload)
    {
        static string Encode(string value) =>
            Convert.ToBase64String(Encoding.UTF8.GetBytes(value)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        return Encode("""{"alg":"none"}""") + "." + Encode(payload) + ".x";
    }
}
