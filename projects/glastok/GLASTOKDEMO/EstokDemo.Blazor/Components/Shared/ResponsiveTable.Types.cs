using Microsoft.AspNetCore.Components;

namespace EstokDemo.Blazor.Components.Shared;

/// <summary>
/// Internal contract used by <see cref="Column{TItem}"/> to register itself with
/// its parent <see cref="ResponsiveTable{TItem}"/> via cascading parameter.
/// </summary>
public interface IColumnRegistry<TItem>
{
    void Register(ColumnDefinition<TItem> column);
    void Unregister(ColumnDefinition<TItem> column);
    void NotifyChanged();
}

/// <summary>
/// Mutable column definition produced by a <see cref="Column{TItem}"/> instance and
/// consumed by <see cref="ResponsiveTable{TItem}"/> during render.
/// </summary>
public sealed class ColumnDefinition<TItem>
{
    public string Title { get; set; } = string.Empty;
    public Func<TItem, object?>? Field { get; set; }
    public RenderFragment<TItem>? Template { get; set; }
    public string Align { get; set; } = "left";
    public string? Width { get; set; }
    public string? Hide { get; set; }
    public bool Sortable { get; set; } = false;
    public string? SortKey { get; set; }
}

/// <summary>
/// Sort direction used by <see cref="ResponsiveTable{TItem}"/> when a sortable
/// column header is activated.
/// </summary>
public enum SortDirection
{
    None,
    Ascending,
    Descending
}

/// <summary>
/// Payload emitted by <see cref="ResponsiveTable{TItem}"/>.OnSortChanged so the
/// host page can re-query the data source.
/// </summary>
public sealed record SortChange(string SortKey, SortDirection Direction);
