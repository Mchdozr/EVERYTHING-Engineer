namespace EstokDemo.Application.DTOs;

// Satış Trendleri Raporu — Türkiye günü başına toplam (FON-11, PRF-04). Satış rakamları kesilmiş
// satış faturalarından (iskonto sonrası, KDV hariç); giriş/çıkış stok hareketlerinden. Ürün bazlı
// kırılım "En Çok Satanlar" raporundadır.
public class SalesTrendReportDto
{
    /// <summary>Türkiye takvim günü (saat kısmı 00:00).</summary>
    public DateTime Date { get; set; }
    /// <summary>Giriş, çıkış ve satış hareketlerinin sayısı.</summary>
    public int TotalMovements { get; set; }
    /// <summary>Kesilmiş satış faturalarındaki miktar.</summary>
    public decimal TotalQuantity { get; set; }
    /// <summary>Kesilmiş satış faturalarındaki tutar (iskonto sonrası, KDV hariç).</summary>
    public decimal TotalValue { get; set; }
    /// <summary>O gün kesilmiş satış faturası sayısı.</summary>
    public int InvoiceCount { get; set; }
    public decimal InQuantity { get; set; }
    /// <summary>Depodan fiziksel çıkış: manuel çıkış + fatura stok düşümü.</summary>
    public decimal OutQuantity { get; set; }
}

// En Çok Satan Ürünler — kesilmiş satış faturası satırlarından (FON-11)
public class TopSellingProductDto
{
    public int ProductId { get; set; }
    public string ProductCode { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string? CategoryName { get; set; }
    public decimal TotalSold { get; set; }
    /// <summary>Satış tutarı (iskonto sonrası, KDV hariç).</summary>
    public decimal TotalRevenue { get; set; }
    /// <summary>Fatura satırı sayısı.</summary>
    public int MovementCount { get; set; }
}

// Kârlılık Analizi — satış geliri kesilmiş satış faturalarından (FON-11). Ürünlerde maliyet
// (alış fiyatı) tutulmadığı için kâr değil, gelir ve ortalama satış fiyatı gösterilir.
public class ProfitabilityReportDto
{
    public int ProductId { get; set; }
    public string ProductCode { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string? CategoryName { get; set; }
    /// <summary>Güncel liste fiyatı.</summary>
    public decimal UnitPrice { get; set; }
    public decimal TotalSold { get; set; }
    /// <summary>Satış tutarı (iskonto sonrası, KDV hariç).</summary>
    public decimal TotalRevenue { get; set; }
    /// <summary>Gerçekleşen ortalama satış fiyatı (gelir / miktar).</summary>
    public decimal AveragePrice { get; set; }
    public decimal CurrentStock { get; set; }
    /// <summary>Stok × güncel liste fiyatı.</summary>
    public decimal StockValue { get; set; }
}

// Stok Yaşlandırma Raporu
public class StockAgingReportDto
{
    public int ProductId { get; set; }
    public string ProductCode { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public int WarehouseId { get; set; }
    public string WarehouseName { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    public DateTime? LastInDate { get; set; }
    public DateTime? LastOutDate { get; set; }
    public int DaysInStock { get; set; }
    public string AgingCategory { get; set; } = string.Empty; // Yeni, Orta, Eski, Çok Eski
}

