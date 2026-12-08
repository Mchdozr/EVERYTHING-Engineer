using Xunit;

namespace EstokDemo.Tests.Unit.Components;

public sealed class SearchableSelectResilienceTests
{
    [Fact]
    public void RemoteLoading_HasErrorBoundaryRetryAndStaleGenerationGuard()
    {
        var component = File.ReadAllText(Path.Combine(
            FindProjectRoot(),
            "EstokDemo.Blazor",
            "Components",
            "Shared",
            "SearchableSelect.razor"));

        Assert.Contains("public int MinSearchLength { get; set; } = 0", component);
        Assert.Contains("await LoadOptionsAsync(searchText.Trim(), searchCancellation, debounce: false)", component);
        Assert.Contains("LoadOptionsAsync", component);
        Assert.Contains("catch (HttpRequestException", component);
        Assert.Contains("\"ApiRequestException\"", component);
        Assert.Contains("ReferenceEquals(searchCancellation, currentCancellation)", component);
        Assert.Contains("role=\"alert\"", component);
        Assert.Contains("RetrySearchAsync", component);
        Assert.Contains("catch (OperationCanceledException)", component);
    }

    private static string FindProjectRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "EstokDemo.Blazor")))
                return directory.FullName;
            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Project root not found.");
    }
}
