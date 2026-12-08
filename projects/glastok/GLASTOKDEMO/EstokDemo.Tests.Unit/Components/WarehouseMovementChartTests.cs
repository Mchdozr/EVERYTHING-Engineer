using System.Globalization;
using EstokDemo.Blazor.Components.Shared;
using Xunit;

namespace EstokDemo.Tests.Unit.Components;

public class WarehouseMovementChartTests
{
    [Fact]
    public void FormatCssPercent_ShouldUseDotDecimal_UnderTurkishCulture()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
            Assert.Contains(',', (56.15).ToString("F2"));
            Assert.Equal("56.15%", WarehouseMovementChart.FormatCssPercent(56.147));
            Assert.Equal("100%", WarehouseMovementChart.FormatCssPercent(100));
            Assert.DoesNotContain(',', WarehouseMovementChart.FormatCssPercent(33.3));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Component_ShouldExpose_InboundAndOutboundSeries()
    {
        var root = FindProjectRoot();
        var component = File.ReadAllText(Path.Combine(
            root, "EstokDemo.Blazor", "Components", "Shared", "WarehouseMovementChart.razor"));

        Assert.Contains("InboundValue", component);
        Assert.Contains("OutboundValue", component);
        Assert.Contains("warehouse-movement-chart__bar--inbound", component);
        Assert.Contains("warehouse-movement-chart__bar--outbound", component);
        Assert.Contains("aria-label", component);
        Assert.Contains("SelectSeries", component);
        Assert.Contains("aria-pressed", component);
        Assert.Contains("@key=\"animationKey\"", component);
        Assert.Contains("FormatCssPercent", component);
        Assert.DoesNotContain(":F2}%", component);
        Assert.Contains("InvariantCulture", component);
    }

    [Fact]
    public void Home_ShouldConsume_PreAggregatedMovementDirectionByWarehouse()
    {
        var root = FindProjectRoot();
        var home = File.ReadAllText(Path.Combine(
            root, "EstokDemo.Blazor", "Components", "Pages", "Home.razor"));

        Assert.Contains("WarehouseMovementChart.ChartItem", home);
        Assert.Contains("summary.WarehouseMovements", home);
        Assert.Contains("InboundValue = (double)item.Inbound", home);
        Assert.Contains("OutboundValue = (double)item.Outbound", home);
    }

    private static string FindProjectRoot()
    {
        var directory = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (directory is not null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "EstokDemo.Blazor")))
                return directory.FullName;

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Project root bulunamadı.");
    }
}
