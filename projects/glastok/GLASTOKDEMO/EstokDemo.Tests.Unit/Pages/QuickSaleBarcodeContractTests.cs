using Xunit;

namespace EstokDemo.Tests.Unit.Pages;

public sealed class QuickSaleBarcodeContractTests
{
    [Fact]
    public void BarcodeFlow_UsesRemoteExactLookupAndGuardsDuplicateRows()
    {
        var page = File.ReadAllText(Path.Combine(
            FindProjectRoot(),
            "EstokDemo.Blazor",
            "Components",
            "Pages",
            "QuickSale.razor"));

        Assert.Contains("GetProductByBarcodeAsync(code, _barcodeLookupCancellation.Token)", page);
        Assert.Contains("_barcodeQueue.TryEnqueue(code, out var overflow)", page);
        Assert.Contains("DrainAsync(TryAddByBarcode, _barcodeLookupCancellation.Token)", page);
        Assert.Contains("disabled=\"@(!canUseQuickSale)\"", page);
        Assert.Contains("cartItems.FirstOrDefault(c => c.ProductId == product.Id)", page);
        Assert.DoesNotContain("_barcodeLookupInProgress", page);
        Assert.DoesNotContain("products.FirstOrDefault(p =>", page);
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
