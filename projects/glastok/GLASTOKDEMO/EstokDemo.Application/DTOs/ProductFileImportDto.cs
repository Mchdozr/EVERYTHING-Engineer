namespace EstokDemo.Application.DTOs;

public class ProductFileRow
{
    public int RowNumber { get; set; }
    public string? Code { get; set; }
    public string Name { get; set; } = string.Empty;
    public decimal UnitPrice { get; set; }
    public string? Barcode { get; set; }
    public string? Description { get; set; }
    public decimal MinStockLevel { get; set; }
    public string? CategoryName { get; set; }
    /// <summary>FON-18: birim kodu, adı veya sembolü (adet, Metre, m²...); boşsa Adet.</summary>
    public string? UnitName { get; set; }
    public string? ParseError { get; set; }
}

public class ProductFileImportResultDto
{
    public int ImportedCount { get; set; }
    public int FailedCount { get; set; }
    public List<ProductFileImportFailureDto> Failures { get; set; } = new();
}

public class ProductFileImportFailureDto
{
    public int RowNumber { get; set; }
    public string? Code { get; set; }
    public string? Name { get; set; }
    public string Error { get; set; } = string.Empty;
}

/// <summary>İÇE-03: içe aktarmadan önce ön izleme — algılanan başlık satırı, sütunlar ve ilk satırlar.</summary>
public class ProductFilePreviewDto
{
    /// <summary>Başlık satırı (1'den başlar, boş satırlar sayılmaz); null = başlık bulunamadı.</summary>
    public int? HeaderRow { get; set; }
    public List<string> HeaderCells { get; set; } = new();
    /// <summary>Alan (code, name, price, barcode, description, min, category) → sütun (0'dan başlar).</summary>
    public Dictionary<string, int> Columns { get; set; } = new();
    public int TotalRows { get; set; }
    public int ErrorRows { get; set; }
    public List<ProductFileRow> Rows { get; set; } = new();
}
