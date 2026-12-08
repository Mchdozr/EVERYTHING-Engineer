namespace EstokDemo.Blazor.Components.Layout.Models;

public class MenuItem
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? SectionTitle { get; set; }
    public string Href { get; set; } = string.Empty;
    public string IconType { get; set; } = string.Empty;
    public int Order { get; set; }
    public bool IsVisible { get; set; } = true;
    public bool IsSectionHeader { get; set; }
}

