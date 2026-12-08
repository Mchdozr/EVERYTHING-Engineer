using Xunit;

namespace EstokDemo.Tests.Unit.Infrastructure;

public sealed class QuantityDeltaMigrationTests
{
    [Fact]
    public void MigrationAndSnapshot_ShouldContainNullableQuantityDeltaOnly()
    {
        var root = FindProjectRoot();
        var migration = Directory.GetFiles(
                Path.Combine(root, "EstokDemo.Infrastructure", "Migrations"),
                "*_AddStockMovementQuantityDelta.cs")
            .Single();
        var content = File.ReadAllText(migration);
        var snapshot = File.ReadAllText(Path.Combine(
            root,
            "EstokDemo.Infrastructure",
            "Migrations",
            "ApplicationDbContextModelSnapshot.cs"));

        Assert.Contains("name: \"QuantityDelta\"", content);
        Assert.Contains("nullable: true", content);
        Assert.DoesNotContain("FulfillmentStatus", content);
        Assert.DoesNotContain("UpdateData", content);
        // FON-18: kolon sonradan decimal(18,3)'e çevrildi; hâlâ nullable.
        Assert.Contains("b.Property<decimal?>(\"QuantityDelta\")", snapshot);
    }

    private static string FindProjectRoot()
    {
        var directory = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (directory is not null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "EstokDemo.Infrastructure")))
                return directory.FullName;
            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Project root bulunamadı.");
    }
}
