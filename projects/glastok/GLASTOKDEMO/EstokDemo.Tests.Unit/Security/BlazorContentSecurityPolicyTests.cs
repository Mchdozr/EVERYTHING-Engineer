using System.Text.RegularExpressions;
using EstokDemo.Blazor.Security;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace EstokDemo.Tests.Unit.Security;

/// <summary>
/// GÜV-13: arayüz katı CSP ile çalışır (satır içi script yok). Bir bileşene satır içi script veya
/// onclick="..." gibi olay özniteliği eklenirse CSP bunu sessizce engeller; bu test önceden yakalar.
/// </summary>
public sealed class BlazorContentSecurityPolicyTests
{
    private static readonly Regex InlineScript = new(@"<script(?![^>]*\bsrc\s*=)[^>]*>", RegexOptions.IgnoreCase);
    // HTML olay öznitelikleri (onclick="..."; küçük harf) ve javascript: bağlantıları. @onclick gibi
    // Blazor olayları ve OnClick gibi bileşen parametreleri hariç.
    private static readonly Regex InlineHandler = new(@"(?<![@\w-])on[a-z]+\s*=\s*[""']");
    private static readonly Regex ScriptUrl = new(@"javascript:", RegexOptions.IgnoreCase);

    [Fact]
    public void Policy_BlocksInlineScriptAndFraming()
    {
        var context = new DefaultHttpContext();
        context.Request.Host = new HostString("demo.glastok.com");

        var policy = SecurityHeaders.ContentSecurityPolicy(context.Request);

        Assert.Contains("script-src 'self';", policy);
        Assert.DoesNotContain("unsafe-eval", policy);
        Assert.Contains("frame-ancestors 'none'", policy);
        Assert.Contains("object-src 'none'", policy);
        Assert.Contains("connect-src 'self' wss://demo.glastok.com", policy);
    }

    [Fact]
    public void Markup_HasNoInlineScriptsOrHandlers()
    {
        var blazorRoot = Path.Combine(FindProjectRoot(), "EstokDemo.Blazor");
        var offenders = Directory
            .EnumerateFiles(Path.Combine(blazorRoot, "Components"), "*.razor", SearchOption.AllDirectories)
            .Append(Path.Combine(blazorRoot, "wwwroot", "index.html"))
            .Where(File.Exists)
            .SelectMany(file => File.ReadAllLines(file)
                .Select((line, index) => (file, line, number: index + 1)))
            .Where(item => InlineScript.IsMatch(item.line)
                || InlineHandler.IsMatch(item.line)
                || ScriptUrl.IsMatch(item.line))
            .Select(item => $"{Path.GetRelativePath(blazorRoot, item.file)}:{item.number}: {item.line.Trim()}")
            .ToList();

        Assert.Empty(offenders);
    }

    private static string FindProjectRoot()
    {
        var directory = Directory.GetCurrentDirectory();
        while (directory != null)
        {
            if (Directory.Exists(Path.Combine(directory, "EstokDemo.API"))
                && Directory.Exists(Path.Combine(directory, "EstokDemo.Blazor")))
            {
                return directory;
            }

            directory = Directory.GetParent(directory)?.FullName;
        }

        throw new DirectoryNotFoundException("Proje kökü bulunamadı.");
    }
}
