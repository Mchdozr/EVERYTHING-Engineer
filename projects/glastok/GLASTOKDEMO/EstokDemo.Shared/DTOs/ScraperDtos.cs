using EstokDemo.Application.DTOs;

namespace EstokDemo.Shared.DTOs;

/// <summary>
/// Scraper preview response
/// </summary>
public class ScraperPreviewResponse
{
    public bool Success { get; set; }
    public List<ProductDto> Products { get; set; } = new();
    public int Count { get; set; }
    public string? Message { get; set; }
}

/// <summary>
/// Scraper import response
/// </summary>
public class ScraperImportResponse
{
    public bool Success { get; set; }
    public int ImportedCount { get; set; }
    public string? Message { get; set; }
}

/// <summary>
/// Scraper import request
/// </summary>
public class ScraperImportRequest
{
    public string Url { get; set; } = string.Empty;
    public int CategoryId { get; set; } = 1;
}
