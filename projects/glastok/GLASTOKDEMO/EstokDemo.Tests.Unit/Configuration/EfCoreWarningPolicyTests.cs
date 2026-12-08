using System.Text.Json;
using EstokDemo.API.Configuration;
using EstokDemo.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EstokDemo.Tests.Unit.Configuration;

public sealed class EfCoreWarningPolicyTests
{
    [Theory]
    [InlineData("Development")]
    [InlineData("Performance")]
    [InlineData("Test")]
    public void MultipleCollectionInclude_Throws_InRegressionEnvironments(string environmentName)
    {
        using var context = CreateContext(environmentName);

        Assert.Throws<InvalidOperationException>(() => BuildMultipleCollectionQuery(context).ToQueryString());
    }

    [Fact]
    public void MultipleCollectionInclude_Logs_InProduction()
    {
        using var context = CreateContext("Production");

        var sql = BuildMultipleCollectionQuery(context).ToQueryString();

        Assert.Contains("StockLevels", sql, StringComparison.Ordinal);
        Assert.Contains("StockMovements", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void ProductionConfiguration_KeepsDatabaseCommandAtWarning()
    {
        var root = FindProjectRoot();
        var compose = File.ReadAllText(Path.Combine(root, "docker-compose.prod.yml"));
        Assert.Contains(
            "Logging__LogLevel__Microsoft.EntityFrameworkCore.Database.Command: Warning",
            compose,
            StringComparison.Ordinal);

        var productionPath = Path.Combine(root, "EstokDemo.API", "appsettings.Production.json");
        if (!File.Exists(productionPath))
            return;

        using var document = JsonDocument.Parse(File.ReadAllText(productionPath));
        var level = document.RootElement
            .GetProperty("Logging")
            .GetProperty("LogLevel")
            .GetProperty("Microsoft.EntityFrameworkCore.Database.Command")
            .GetString();

        Assert.Equal("Warning", level);
    }

    private static ApplicationDbContext CreateContext(string environmentName)
    {
        // Test sürecinde yüzlerce farklı bağlam yapılandırması oluşuyor; EF'in ortak servis sağlayıcı
        // önbelleği 20'yi aşınca ManyServiceProvidersCreatedWarning (varsayılan: hata) bu testi düşürmesin.
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=(localdb)\\mssqllocaldb;Database=WarningPolicyOnly;Trusted_Connection=True")
            .EnableServiceProviderCaching(false);
        EfCoreWarningPolicy.Configure(options, environmentName);
        return new ApplicationDbContext(options.Options);
    }

    private static IQueryable<EstokDemo.Core.Entities.Product> BuildMultipleCollectionQuery(
        ApplicationDbContext context)
        => context.Products
            .Include(product => product.StockLevels)
            .Include(product => product.StockMovements);

    private static string FindProjectRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "EstokDemo.API")))
                return directory.FullName;
            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Project root not found.");
    }
}
