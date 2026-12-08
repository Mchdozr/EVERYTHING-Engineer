namespace EstokDemo.Core.Entities;

/// <summary>
/// FON-18: ölçü birimi (adet, metre, m², kg...). <see cref="DecimalPlaces"/> miktarda izin verilen
/// ondalık basamak sayısıdır: adet için 0 (küsuratlı adet satılamaz), metre için 2.
/// Miktarlar veritabanında en fazla <see cref="Quantities.MaxDecimals"/> ondalıkla tutulur.
/// </summary>
public class UnitOfMeasure
{
    /// <summary>Varsayılan birim (Adet); birimi verilmeyen ürünler ve eski kayıtlar.</summary>
    public const int DefaultId = 1;

    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Symbol { get; set; } = string.Empty;
    public int DecimalPlaces { get; set; }
    public bool IsActive { get; set; } = true;

    /// <summary>Miktar bu birimin ondalık hassasiyetine uyuyor mu (ör. adet için tam sayı).</summary>
    public bool Allows(decimal quantity) => Quantities.HasAtMostDecimals(quantity, DecimalPlaces);
}
