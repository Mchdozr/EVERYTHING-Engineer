using EstokDemo.Blazor.Services;
using EstokDemo.Core.Entities;
using EstokDemo.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Xunit;

namespace EstokDemo.Tests.Unit.Pages;

/// <summary>
/// Arayüz ve marka P0 düzeltmelerinin geri gelmemesi için kaynak sözleşmeleri
/// (UI-01, UI-04, UI-06, ÜRN-01, ÜRN-08).
/// </summary>
public sealed class UiP0ContractTests
{
    private const string DrawerAboveBackdrop = "z-index: calc(var(--gs-z-modal-backdrop, 1040) + 1);";

    [Fact]
    public void MobileDrawer_IsAboveBackdrop()
    {
        // UI-01: menü 1030, arka plan katmanı 1040 idi; menü linkine dokununca yalnızca menü kapanıyordu.
        Assert.Contains(DrawerAboveBackdrop, Read("EstokDemo.Blazor", "wwwroot", "css", "glasstock-design-system.css"));
        Assert.Contains(DrawerAboveBackdrop, Read("EstokDemo.Blazor", "Components", "Layout", "MainLayout.razor.css"));

        // Masaüstü kuralı ID seçicili (aside#sidebar.gs-sidebar, z-index 30); mobil kuralı en az aynı
        // güçte seçiciyle yazılmazsa tarayıcıda yine 30 kalıyor (ilk düzeltme bu yüzden etkisizdi).
        var layout = Read("EstokDemo.Blazor", "Components", "Layout", "MainLayout.razor.css").Replace("\r\n", "\n");
        var media = layout.IndexOf("@media (max-width: 1023.98px)", StringComparison.Ordinal);
        Assert.True(media > 0);
        Assert.True(layout.IndexOf("aside#sidebar.gs-sidebar,\n    #sidebar.gs-sidebar {\n        " + DrawerAboveBackdrop, media, StringComparison.Ordinal) > media,
            "Mobil çekmece z-index kuralı masaüstü kuralıyla aynı seçici gücünde olmalı");
    }

    [Fact]
    public void ErrorBar_IsHiddenGlobally_ForEveryLayout()
    {
        // UI-06: gizleme kuralı yalnızca MainLayout'un scoped CSS'indeydi; giriş sayfalarında hep görünüyordu.
        var css = Read("EstokDemo.Blazor", "wwwroot", "css", "glasstock-design-system.css");
        Assert.Contains("#blazor-error-ui.gs-error-ui {\n    display: none;", css.Replace("\r\n", "\n"));
        Assert.Contains("id=\"blazor-error-ui\" class=\"gs-error-ui\"", Read("EstokDemo.Blazor", "Components", "Layout", "EmptyLayout.razor"));
    }

    [Fact]
    public void StockMovementForm_RendersOnlyWithEditContext()
    {
        // UI-04: yetkisiz kullanıcıda EditContext yokken EditForm render edilip devre çöküyordu.
        var page = Read("EstokDemo.Blazor", "Components", "Pages", "StockMovementEdit.razor");
        var guard = page.IndexOf("@if (_editContext != null)", StringComparison.Ordinal);
        var form = page.IndexOf("<EditForm EditContext=\"@_editContext\"", StringComparison.Ordinal);
        Assert.True(guard > 0 && guard < form);
    }

    [Fact]
    public void EInvoice_IsHiddenByDefault_InEveryEntryPoint()
    {
        // ÜRN-08: kapsam dışı e-Fatura modülü canlıda görünüyordu.
        Assert.False(new FeatureFlags().EInvoice);
        Assert.Contains("\"EInvoice\": false", Read("EstokDemo.Blazor", "appsettings.json"));
        foreach (var file in new[]
                 {
                     new[] { "Components", "Layout", "NavMenu.razor" },
                     new[] { "Components", "Pages", "EInvoiceHistory.razor" },
                     new[] { "Components", "Pages", "InvoiceDetail.razor" },
                     new[] { "Components", "Pages", "SettingsSections", "SettingsCompany.razor" },
                     new[] { "Components", "Pages", "Admin", "UserManagement.razor" }
                 })
        {
            Assert.Contains("Features.EInvoice", Read(new[] { "EstokDemo.Blazor" }.Concat(file).ToArray()));
        }
    }

    [Fact]
    public void Branding_HasNoDemoName()
    {
        // ÜRN-01
        Assert.DoesNotContain("Demo", Read("EstokDemo.Blazor", "wwwroot", "manifest.json"));
    }

    [Fact]
    public void Model_HasNoSeedCategories()
    {
        // ÜRN-01: "Elektronik/Gıda/Giyim" her kuruluma geliyordu; migration kullanılmayanları siler.
        using var context = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

        var model = context.GetService<Microsoft.EntityFrameworkCore.Metadata.IDesignTimeModel>().Model;
        Assert.Empty(model.FindEntityType(typeof(Category))!.GetSeedData());

        var migration = Read("EstokDemo.Infrastructure", "Migrations", "20261009150949_RemoveUnusedSeedCategories.cs");
        Assert.Contains("NOT EXISTS (SELECT 1 FROM [Products] AS p WHERE p.[CategoryId] = c.[Id])", migration);
        Assert.DoesNotContain("DeleteData(", migration);
    }

    private static string Read(params string[] parts)
        => File.ReadAllText(Path.Combine(new[] { FindSolutionRoot() }.Concat(parts).ToArray()));

    private static string FindSolutionRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "EstokDemo.Blazor")))
                return directory.FullName;
            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Solution root not found.");
    }
}
