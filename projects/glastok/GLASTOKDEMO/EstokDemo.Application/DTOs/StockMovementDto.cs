using System.ComponentModel.DataAnnotations;
using EstokDemo.Core.Entities;

namespace EstokDemo.Application.DTOs;

/// <summary>
/// Stok hareketi detay DTO
/// Tüm stok hareketlerinin listesi ve detayları için kullanılır
/// </summary>
public class StockMovementDto
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public string? ProductName { get; set; }

    /// <summary>
    /// Kaynak depo ID (In/Out/Adjustment/Return için tek depo, Transfer için kaynak depo)
    /// </summary>
    public int WarehouseId { get; set; }
    public string? WarehouseName { get; set; }

    /// <summary>
    /// Hedef depo ID (sadece Transfer işlemlerinde dolu)
    /// Transfer dışındaki işlemlerde null
    /// </summary>
    public int? DestinationWarehouseId { get; set; }
    public string? DestinationWarehouseName { get; set; }

    public MovementType MovementType { get; set; }

    [Range(0.001, 999_999.0)]
    public decimal Quantity { get; set; }

    /// <summary>FON-18: ürünün birim sembolü (liste gösterimi için).</summary>
    public string UnitSymbol { get; set; } = "adet";

    public DateTime Date { get; set; }
    public int? UserId { get; set; }
    public string? UserName { get; set; }
    public string? Notes { get; set; }
}

/// <summary>
/// Yeni stok hareketi oluşturma DTO
/// Tüm stok hareket tiplerini destekler (In, Out, Transfer, Adjustment, Return)
/// </summary>
public class CreateStockMovementDto
{
    [Range(1, int.MaxValue)]
    public int ProductId { get; set; }

    /// <summary>
    /// Kaynak depo ID
    /// - In: mal giren depo
    /// - Out: mal çıkan depo
    /// - Transfer: kaynak depo (mal çıkan)
    /// - Adjustment: sayım yapılan depo
    /// - Return: iade alınan depo
    /// </summary>
    [Range(1, int.MaxValue)]
    public int WarehouseId { get; set; }

    /// <summary>
    /// Hedef depo ID (sadece Transfer için zorunlu)
    /// Transfer işleminde kaynak depodan hedef depoya mal transferi
    /// Diğer işlem tiplerinde null olmalı, aksi halde validasyon hatası
    /// </summary>
    public int? DestinationWarehouseId { get; set; }

    public MovementType MovementType { get; set; }

    /// <summary>
    /// Adjustment (sayım) için depoda sayılan fiili miktar — 0 olabilir (rafta hiç kalmamış).
    /// Diğer tiplerde hareket miktarı (en az 1; doğrulayıcı).
    /// </summary>
    [Range(0.0, 999_999.0)]
    public decimal Quantity { get; set; }

    [StringLength(1000)]
    public string? Notes { get; set; }
}

/// <summary>
/// Stok hareketi güncelleme DTO
/// Sadece Notes alanı güncellenebilir - diğer değişiklikler veri bütünlüğünü bozar
/// </summary>
public class UpdateStockMovementDto
{
    /// <summary>
    /// Güncellenen notlar
    /// </summary>
    [StringLength(1000)]
    public string? Notes { get; set; }
}

