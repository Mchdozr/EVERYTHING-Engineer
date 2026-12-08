using EstokDemo.Blazor.Components.Layout.Models;
using Microsoft.JSInterop;
using System.Text.Json;

namespace EstokDemo.Blazor.Components.Layout.Services;

public class MenuService : IMenuService
{
    private readonly IJSRuntime _jsRuntime;
    private const string StorageKey = "glastok_menu_items";

    public MenuService(IJSRuntime jsRuntime)
    {
        _jsRuntime = jsRuntime;
    }

    public async Task<List<MenuItem>> GetMenuItemsAsync()
    {
        try
        {
            var json = await _jsRuntime.InvokeAsync<string>("localStorage.getItem", StorageKey);
            if (string.IsNullOrEmpty(json))
            {
                return GetDefaultMenuItems();
            }

            var items = JsonSerializer.Deserialize<List<MenuItem>>(json);
            if (items == null) return GetDefaultMenuItems();

            var defaults = GetDefaultMenuItems();
            var existingIds = items.Select(i => i.Id).ToHashSet();
            var newItems = defaults.Where(d => !existingIds.Contains(d.Id)).ToList();
            if (newItems.Count > 0)
            {
                items.AddRange(newItems);
                items = items.OrderBy(i => i.Order).ToList();
                await SaveMenuItemsAsync(items);
            }

            return items;
        }
        catch
        {
            return GetDefaultMenuItems();
        }
    }

    public async Task SaveMenuItemsAsync(List<MenuItem> items)
    {
        try
        {
            var json = JsonSerializer.Serialize(items);
            await _jsRuntime.InvokeVoidAsync("localStorage.setItem", StorageKey, json);
        }
        catch
        {
            // Silently fail if localStorage is not available
        }
    }

    public async Task ResetMenuItemsAsync()
    {
        try
        {
            await _jsRuntime.InvokeVoidAsync("localStorage.removeItem", StorageKey);
        }
        catch
        {
            // Silently fail if localStorage is not available
        }
    }

    private List<MenuItem> GetDefaultMenuItems()
    {
        return new List<MenuItem>
        {
            new MenuItem { Id = "home", Title = "Ana Sayfa", Href = "/", IconType = "Home", Order = 0, IsSectionHeader = false },
            new MenuItem { Id = "section-inventory", Title = "Envanter", IsSectionHeader = true, Order = 1 },
            new MenuItem { Id = "products", Title = "Urunler", SectionTitle = "Envanter", Href = "/products", IconType = "Package", Order = 2 },
            new MenuItem { Id = "categories", Title = "Kategoriler", SectionTitle = "Envanter", Href = "/categories", IconType = "Tag", Order = 3 },
            new MenuItem { Id = "warehouses", Title = "Depolar", SectionTitle = "Envanter", Href = "/warehouses", IconType = "Warehouse", Order = 4 },
            new MenuItem { Id = "section-sales", Title = "Satis", IsSectionHeader = true, Order = 5 },
            new MenuItem { Id = "customers", Title = "Musteriler", SectionTitle = "Satis", Href = "/customers", IconType = "Users", Order = 6 },
            new MenuItem { Id = "sales-orders", Title = "Siparisler", SectionTitle = "Satis", Href = "/sales-orders", IconType = "ShoppingCart", Order = 7 },
            new MenuItem { Id = "quick-sale", Title = "Hizli Satis", SectionTitle = "Satis", Href = "/quick-sale", IconType = "Zap", Order = 8 },
            new MenuItem { Id = "invoices", Title = "Faturalar", SectionTitle = "Satis", Href = "/invoices", IconType = "FileText", Order = 9 },
            new MenuItem { Id = "section-operations", Title = "Islemler", IsSectionHeader = true, Order = 10 },
            new MenuItem { Id = "stock-movements", Title = "Stok Hareketleri", SectionTitle = "Islemler", Href = "/stock-movements", IconType = "TruckIn", Order = 11 },
            new MenuItem { Id = "section-reports", Title = "Raporlar", IsSectionHeader = true, Order = 12 },
            new MenuItem { Id = "stock-report", Title = "Stok Raporu", SectionTitle = "Raporlar", Href = "/reports/stock", IconType = "ChartBar", Order = 13 },
            new MenuItem { Id = "advanced-reports", Title = "Gelismis Raporlar", SectionTitle = "Raporlar", Href = "/reports/advanced", IconType = "ChartLine", Order = 14 }
        };
    }
}

