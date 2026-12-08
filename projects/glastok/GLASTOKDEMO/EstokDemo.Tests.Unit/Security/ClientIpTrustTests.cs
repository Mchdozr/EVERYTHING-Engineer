using System.Net;
using System.Security.Claims;
using EstokDemo.API.Helpers;
using EstokDemo.API.Options;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace EstokDemo.Tests.Unit.Security;

/// <summary>
/// GÜV-01 — X-Client-IP yalnızca güvenilen çağırandan kabul edilir; GÜV-14 — rate limit bölümü kullanıcıya göre.
/// </summary>
public sealed class ClientIpTrustTests
{
    private const string SpoofedIp = "203.0.113.7";

    private static TrustedProxyRegistry Registry(
        string environment = "Production",
        string[]? proxies = null,
        string[]? hosts = null,
        bool? trustLoopback = null)
    {
        var env = new Mock<IHostEnvironment>();
        env.Setup(e => e.EnvironmentName).Returns(environment);
        var options = Microsoft.Extensions.Options.Options.Create(new ClientIpOptions
        {
            TrustedProxies = proxies ?? Array.Empty<string>(),
            TrustedProxyHosts = hosts ?? Array.Empty<string>(),
            TrustLoopback = trustLoopback
        });
        return new TrustedProxyRegistry(options, env.Object, NullLogger<TrustedProxyRegistry>.Instance);
    }

    private static DefaultHttpContext Request(TrustedProxyRegistry registry, string remoteIp, string? header = SpoofedIp)
    {
        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddSingleton(registry).BuildServiceProvider()
        };
        context.Connection.RemoteIpAddress = IPAddress.Parse(remoteIp);
        if (header != null)
            context.Request.Headers[ClientIpResolver.ClientIpHeaderName] = header;
        return context;
    }

    [Theory]
    [InlineData("172.18.0.1")]   // Plesk nginx → 127.0.0.1:8080 → Docker köprü ağ geçidi
    [InlineData("10.0.0.9")]
    [InlineData("192.168.1.20")]
    public void PrivateNetworkCaller_NotConfigured_HeaderIgnored(string remoteIp)
    {
        // Önceden her özel ağ adresine güveniliyordu: başlık her denemede değiştirilince login limiti atlanıyordu.
        using var registry = Registry();

        Assert.Equal(remoteIp, ClientIpResolver.ResolveForLogin(Request(registry, remoteIp)));
    }

    [Fact]
    public void ConfiguredProxy_HeaderUsed()
    {
        using var registry = Registry(proxies: ["172.18.0.5"]);

        Assert.Equal(SpoofedIp, ClientIpResolver.ResolveForLogin(Request(registry, "172.18.0.5")));
        Assert.Equal(SpoofedIp, ClientIpResolver.ResolveForLogin(Request(registry, "::ffff:172.18.0.5")));
    }

    [Fact]
    public void ConfiguredProxy_InvalidHeader_FallsBackToRemote()
    {
        using var registry = Registry(proxies: ["172.18.0.5"]);

        Assert.Equal("172.18.0.5", ClientIpResolver.ResolveForLogin(Request(registry, "172.18.0.5", header: "not-an-ip")));
    }

    [Theory]
    [InlineData("Development", null, true)]
    [InlineData("Production", null, false)]
    [InlineData("Production", true, true)]
    public void Loopback_TrustedOnlyInDevelopmentOrWhenEnabled(string environment, bool? trustLoopback, bool trusted)
    {
        using var registry = Registry(environment, trustLoopback: trustLoopback);

        var resolved = ClientIpResolver.ResolveForLogin(Request(registry, "127.0.0.1"));

        Assert.Equal(trusted ? SpoofedIp : "127.0.0.1", resolved);
    }

    [Fact]
    public async Task HostName_IsResolvedToTrustedAddresses()
    {
        using var registry = Registry(hosts: ["localhost"], trustLoopback: false);

        await registry.RefreshAsync();

        Assert.True(registry.IsTrusted(IPAddress.Loopback) || registry.IsTrusted(IPAddress.IPv6Loopback));
        Assert.False(registry.IsTrusted(IPAddress.Parse("172.18.0.1")));
    }

    [Fact]
    public void RateLimitPartition_AuthenticatedRequest_UsesUserNotIp()
    {
        using var registry = Registry();
        var first = Request(registry, "172.18.0.3");
        var second = Request(registry, "172.18.0.3");
        first.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "7")], "test"));
        second.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "8")], "test"));

        // Aynı Blazor konteynerinden gelen iki kullanıcı ayrı kotada sayılır.
        Assert.Equal("user:7", ClientIpResolver.ResolveRateLimitPartition(first));
        Assert.Equal("user:8", ClientIpResolver.ResolveRateLimitPartition(second));
    }

    [Fact]
    public void RateLimitPartition_Anonymous_UsesResolvedClientIp()
    {
        using var registry = Registry(proxies: ["172.18.0.3"]);

        Assert.Equal($"ip:{SpoofedIp}", ClientIpResolver.ResolveRateLimitPartition(Request(registry, "172.18.0.3")));
        Assert.Equal("ip:172.18.0.1", ClientIpResolver.ResolveRateLimitPartition(Request(registry, "172.18.0.1")));
    }

    [Fact]
    public void Program_RunsRateLimiterAfterAuthentication()
    {
        var program = File.ReadAllText(Path.Combine(FindSolutionRoot(), "EstokDemo.API", "Program.cs"));

        var authentication = program.IndexOf("app.UseAuthentication();", StringComparison.Ordinal);
        var rateLimiter = program.IndexOf("app.UseRateLimiter();", StringComparison.Ordinal);
        Assert.True(authentication > 0 && rateLimiter > authentication,
            "UseRateLimiter, kullanıcı bazlı bölümleme için UseAuthentication'dan sonra gelmeli (GÜV-14).");
        Assert.DoesNotContain("RemoteIpAddress?.ToString() ?? \"anonymous\"", program);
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
