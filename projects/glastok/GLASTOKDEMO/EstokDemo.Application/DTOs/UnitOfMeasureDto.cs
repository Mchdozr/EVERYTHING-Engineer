namespace EstokDemo.Application.DTOs;

/// <summary>FON-18: ölçü birimi (ürün formu ve miktar girişleri için).</summary>
public class UnitOfMeasureDto
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Symbol { get; set; } = string.Empty;
    public int DecimalPlaces { get; set; }
    public bool IsActive { get; set; }
}
