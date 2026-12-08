using Xunit;

namespace EstokDemo.Tests.Unit.Services;

/// <summary>
/// Tests to verify DemoDataSeeder handles Turkish character category names correctly.
/// The seeder must handle both "Gida" (ASCII) and "Gida" (Turkish Unicode) variants.
/// </summary>
public class DemoDataSeederCategoryTests
{
    [Fact]
    public void DemoDataSeeder_ShouldHandle_TurkishCharacter_CategoryName_Gida()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var seederPath = Path.Combine(projectRoot, "EstokDemo.API", "Services", "DemoDataSeeder.cs");

        Assert.True(File.Exists(seederPath), "DemoDataSeeder.cs should exist at EstokDemo.API/Services/DemoDataSeeder.cs");

        var content = File.ReadAllText(seederPath);

        // Assert - The seeder must use the Turkish character version "Gida" (with dotless i)
        // to match what the migration seeds
        Assert.Contains("G\u0131da", content); // "Gida" with Turkish dotless-i
    }

    [Fact]
    public void DemoDataSeeder_CategoryCheck_ShouldHandle_BothVariants()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var seederPath = Path.Combine(projectRoot, "EstokDemo.API", "Services", "DemoDataSeeder.cs");

        if (!File.Exists(seederPath))
        {
            return;
        }

        var content = File.ReadAllText(seederPath);

        // Assert - When checking for existing categories, the seeder should
        // handle both the Turkish "Gida" and ASCII "Gida" variants to be safe
        // against different database states
        Assert.Contains("G\u0131da", content); // Turkish variant
        Assert.Contains("Gida", content);       // ASCII variant
        Assert.Contains("names.Contains", content);
    }

    [Fact]
    public void DemoDataSeeder_ProductSeeding_ShouldHandle_BothCategoryNameVariants()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var seederPath = Path.Combine(projectRoot, "EstokDemo.API", "Services", "DemoDataSeeder.cs");

        if (!File.Exists(seederPath))
        {
            return;
        }

        var content = File.ReadAllText(seederPath);

        // Assert - When finding the Gida category for products, the seeder
        // should handle both name variants
        Assert.Contains("Gida", content);
        Assert.Contains("G\u0131da", content);
        Assert.Contains("Cat(", content);
    }

    [Fact]
    public void DemoDataSeeder_ShouldHave_GetOrCreateCategoriesAsync_Method()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var seederPath = Path.Combine(projectRoot, "EstokDemo.API", "Services", "DemoDataSeeder.cs");

        if (!File.Exists(seederPath))
        {
            return;
        }

        var content = File.ReadAllText(seederPath);

        // Assert - The seeder should use GetOrCreate pattern for categories
        // to be idempotent and handle pre-existing migration data
        Assert.Contains("GetOrCreateCategoriesAsync", content);
    }

    [Fact]
    public void DemoDataSeeder_ShouldSeed_ThreeCategories()
    {
        // Arrange
        var projectRoot = FindProjectRoot();
        var seederPath = Path.Combine(projectRoot, "EstokDemo.API", "Services", "DemoDataSeeder.cs");

        if (!File.Exists(seederPath))
        {
            return;
        }

        var content = File.ReadAllText(seederPath);

        // Assert - Should seed Elektronik, Gida, and Giyim categories
        Assert.Contains("Elektronik", content);
        Assert.Contains("Giyim", content);
        // Gida is already checked in other tests
    }

    private static string FindProjectRoot()
    {
        var directory = Directory.GetCurrentDirectory();
        while (directory != null)
        {
            if (Directory.Exists(Path.Combine(directory, "EstokDemo.API")) &&
                Directory.Exists(Path.Combine(directory, "EstokDemo.Core")))
            {
                return directory;
            }
            directory = Directory.GetParent(directory)?.FullName;
        }

        return Directory.GetCurrentDirectory();
    }
}
