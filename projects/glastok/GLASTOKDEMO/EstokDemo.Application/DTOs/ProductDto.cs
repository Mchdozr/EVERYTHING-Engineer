using System.ComponentModel.DataAnnotations;

namespace EstokDemo.Application.DTOs;

public class ProductDto
{
    public int Id { get; set; }

    [Required]
    [StringLength(50)]
    public string Code { get; set; } = string.Empty;

    [Required]
    [StringLength(200)]
    public string Name { get; set; } = string.Empty;

    [StringLength(500)]
    public string? Description { get; set; }

    [StringLength(50)]
    public string? Barcode { get; set; }

    public int CategoryId { get; set; }

    /// <summary>
    /// Category name - can be null if category is soft-deleted
    /// </summary>
    public string? CategoryName { get; set; }

    // Üst sınır: FluentValidation (Create/Update DTO) — DataAnnotations Range(typeof(decimal), "...") tr-TR'de patlayabiliyor.
    public decimal UnitPrice { get; set; }

    public decimal StockQuantity { get; set; }

    [Range(0.0, 999_999_999.0)]
    public decimal MinStockLevel { get; set; }

    // FON-18: ölçü birimi; miktar girişinde ondalık sınırı için.
    public int UnitId { get; set; }
    public string UnitSymbol { get; set; } = "adet";
    public string UnitName { get; set; } = "Adet";
    public int UnitDecimals { get; set; }

    public bool IsActive { get; set; }

    /// <summary>Katalog sürümü; düzenleme formu güncellemede geri gönderir (FON-15).</summary>
    public int CatalogVersion { get; set; }
}

public class CreateProductDto
{
    [Required]
    [StringLength(50)]
    public string Code { get; set; } = string.Empty;

    [Required]
    [StringLength(200)]
    public string Name { get; set; } = string.Empty;

    [StringLength(500)]
    public string? Description { get; set; }

    [StringLength(50)]
    public string? Barcode { get; set; }

    [Range(1, int.MaxValue)]
    public int CategoryId { get; set; }

    // Üst sınır: FluentValidation (Create/Update DTO) — DataAnnotations Range(typeof(decimal), "...") tr-TR'de patlayabiliyor.
    public decimal UnitPrice { get; set; }

    [Range(0.0, 999_999_999.0)]
    public decimal MinStockLevel { get; set; }

    /// <summary>FON-18: ölçü birimi; verilmezse Adet.</summary>
    public int? UnitId { get; set; }
}

public class UpdateProductDto
{
    [Required]
    [StringLength(50)]
    public string Code { get; set; } = string.Empty;

    [Required]
    [StringLength(200)]
    public string Name { get; set; } = string.Empty;

    [StringLength(500)]
    public string? Description { get; set; }

    [StringLength(50)]
    public string? Barcode { get; set; }

    [Range(1, int.MaxValue)]
    public int CategoryId { get; set; }

    // Üst sınır: FluentValidation (Create/Update DTO) — DataAnnotations Range(typeof(decimal), "...") tr-TR'de patlayabiliyor.
    public decimal UnitPrice { get; set; }

    [Range(0.0, 999_999_999.0)]
    public decimal MinStockLevel { get; set; }

    /// <summary>FON-18: ölçü birimi; verilmezse değişmez. Stoklu ürünün birimi değiştirilemez.</summary>
    public int? UnitId { get; set; }

    /// <summary>
    /// FON-15: formun açıldığı andaki <see cref="ProductDto.CatalogVersion"/>. Verilirse ve ürün arada
    /// başkası tarafından düzenlendiyse güncelleme 409 ile reddedilir (sessizce üzerine yazılmaz).
    /// Stok hareketleri sürümü değiştirmez.
    /// </summary>
    public int? CatalogVersion { get; set; }

    // Audit High #7: IsActive bilinçli olarak update'te SUNULMUYOR. Eskiden düzenleme
    // formundaki serbest "Aktif" kutusu işaretsiz kaydedilince ürün kazara pasifleşip
    // her listeden/aramadan kayboluyor, /products/edit/{id} ile bile açılamıyordu
    // (kalıcı çıkmaz / veri kaybı). Aktiflik yalnızca açık+onaylı DeleteProductAsync
    // (CanDeleteProducts) ile değişir (CustomerDto ile aynı mass-assignment savunması).
}

