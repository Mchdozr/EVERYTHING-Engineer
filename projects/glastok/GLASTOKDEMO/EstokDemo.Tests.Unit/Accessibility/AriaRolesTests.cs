using Xunit;

namespace EstokDemo.Tests.Unit.Accessibility;

/// <summary>
/// Tests to ensure proper ARIA roles are present in Razor pages
/// </summary>
public class AriaRolesTests
{
    private static readonly string[] TablePages = new[]
    {
        "Products.razor",
        "Categories.razor",
        "Warehouses.razor",
        "StockMovements.razor",
        "Home.razor",
        "ScraperImport.razor"
    };

    [Theory]
    [InlineData("Products.razor")]
    [InlineData("Categories.razor")]
    [InlineData("Warehouses.razor")]
    [InlineData("StockMovements.razor")]
    public void TablePages_ShouldHave_ProperAriaRoles(string pageFileName)
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var pagesPath = Path.Combine(projectRoot, "EstokDemo.Blazor", "Components", "Pages");
        var filePath = Path.Combine(pagesPath, pageFileName);

        if (!File.Exists(filePath))
        {
            // Skip if file doesn't exist
            return;
        }

        var content = File.ReadAllText(filePath);

        // Act & Assert - Tables should have proper ARIA roles
        if (content.Contains("<table"))
        {
            Assert.Contains("role=\"table\"", content);
            Assert.Contains("role=\"row\"", content);
            Assert.Contains("role=\"columnheader\"", content);
            Assert.Contains("role=\"cell\"", content);
        }
    }

    [Fact]
    public void TableHeaders_ShouldHave_AriaLabel_ForEmptyColumns()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var pagesPath = Path.Combine(projectRoot, "EstokDemo.Blazor", "Components", "Pages");

        foreach (var pageFileName in TablePages)
        {
            var filePath = Path.Combine(pagesPath, pageFileName);

            if (!File.Exists(filePath))
                continue;

            var content = File.ReadAllText(filePath);

            // Act & Assert - Empty header columns should have visually-hidden text
            if (content.Contains("<th role=\"columnheader\"><span class=\"visually-hidden\">"))
            {
                // Good - has visually hidden text for screen readers
                Assert.True(true);
            }
            else if (content.Contains("<th></th>") || content.Contains("<th role=\"columnheader\"></th>"))
            {
                // Bad - empty header without screen reader text
                Assert.Fail($"{pageFileName} has empty table headers without screen reader text");
            }
        }
    }

    private static string FindProjectRoot()
    {
        var directory = Directory.GetCurrentDirectory();
        while (directory != null)
        {
            if (Directory.Exists(Path.Combine(directory, "EstokDemo.Blazor")))
            {
                return directory;
            }
            directory = Directory.GetParent(directory)?.FullName;
        }

        return Directory.GetCurrentDirectory();
    }
}
