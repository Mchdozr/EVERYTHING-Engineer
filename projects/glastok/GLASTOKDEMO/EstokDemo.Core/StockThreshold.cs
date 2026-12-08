namespace EstokDemo.Core;

/// <summary>
/// Düşük stok için tek tanım (FON-12): minimum stok tanımlıysa (&gt; 0) ve miktar minimumun altındaysa.
/// Minimum 0 "eşik yok" demektir. Önceden raporlar "miktar &lt;= minimum" kullanıyordu: 0/0 ürünler de
/// düşük sayılıyor (büyük veride 1.211 kaydın 1.170'i gürültü), bildirim tarafı ise minimum 0'ı hariç
/// tutuyordu. EF sorgularında aynı koşul satır içi yazılır (metot SQL'e çevrilemez).
/// </summary>
public static class StockThreshold
{
    public static bool IsLow(decimal quantity, decimal minStockLevel) => minStockLevel > 0 && quantity < minStockLevel;
}
