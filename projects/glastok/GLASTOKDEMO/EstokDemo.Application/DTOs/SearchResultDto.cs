namespace EstokDemo.Application.DTOs;

public class SearchResultDto
{
    public int Id { get; set; }
    public string EntityType { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? Subtitle { get; set; }
    public string? Description { get; set; }
    public string NavigationUrl { get; set; } = string.Empty;
}

public class GlobalSearchResponseDto
{
    public List<SearchResultDto> Products { get; set; } = new();
    public List<SearchResultDto> Categories { get; set; } = new();
    public List<SearchResultDto> Warehouses { get; set; } = new();
    public int TotalCount { get; set; }
}
