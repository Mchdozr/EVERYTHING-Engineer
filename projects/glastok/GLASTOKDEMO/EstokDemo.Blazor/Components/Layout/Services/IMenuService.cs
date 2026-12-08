using EstokDemo.Blazor.Components.Layout.Models;

namespace EstokDemo.Blazor.Components.Layout.Services;

public interface IMenuService
{
    Task<List<MenuItem>> GetMenuItemsAsync();
    Task SaveMenuItemsAsync(List<MenuItem> items);
    Task ResetMenuItemsAsync();
}

