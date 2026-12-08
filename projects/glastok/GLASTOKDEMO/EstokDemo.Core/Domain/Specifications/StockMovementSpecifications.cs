using EstokDemo.Core.Entities;

namespace EstokDemo.Core.Domain.Specifications;

/// <summary>
/// StockMovement entity için specification'lar
/// Her specification farklı bir stok hareketi sorgu mantığını kapsüller
/// </summary>

// ==================== 1. ALL STOCK MOVEMENTS ====================

/// <summary>
/// Tüm stok hareketlerini navigation property'leriyle birlikte getirir
/// Product, Warehouse, DestinationWarehouse ve User ilişkileri eager load edilir
/// Tarihe göre azalan sıralanır (en yeni önce)
/// </summary>
public class AllStockMovementsSpecification : BaseSpecification<StockMovement>
{
    public AllStockMovementsSpecification()
    {
        AddInclude(sm => sm.Product);
        AddInclude("Product.Unit");
        AddInclude(sm => sm.Warehouse);
        AddInclude(sm => sm.DestinationWarehouse);
        AddInclude(sm => sm.User);
        ApplyOrderByDescending(sm => sm.Date);
    }
}

// ==================== 2. STOCK MOVEMENTS BY PRODUCT ====================

/// <summary>
/// Belirli bir ürüne ait tüm stok hareketleri
/// ProductId'ye göre filtreleme yapar
/// Tarihe göre azalan sıralanır (en yeni önce)
/// </summary>
public class StockMovementsByProductSpecification : BaseSpecification<StockMovement>
{
    public StockMovementsByProductSpecification(int productId)
        : base(sm => sm.ProductId == productId)
    {
        AddInclude(sm => sm.Product);
        AddInclude("Product.Unit");
        AddInclude(sm => sm.Warehouse);
        AddInclude(sm => sm.DestinationWarehouse);
        AddInclude(sm => sm.User);
        ApplyOrderByDescending(sm => sm.Date);
    }
}

// ==================== 3. STOCK MOVEMENTS BY WAREHOUSE ====================

/// <summary>
/// Belirli bir depoya ait tüm stok hareketleri
/// Deponun KAYNAK veya HEDEF olduğu tüm hareketler (Transfer için her ikisi de)
/// WarehouseId veya DestinationWarehouseId ile eşleşme
/// Tarihe göre azalan sıralanır
/// </summary>
public class StockMovementsByWarehouseSpecification : BaseSpecification<StockMovement>
{
    public StockMovementsByWarehouseSpecification(int warehouseId)
        : base(sm => sm.WarehouseId == warehouseId || sm.DestinationWarehouseId == warehouseId)
    {
        AddInclude(sm => sm.Product);
        AddInclude("Product.Unit");
        AddInclude(sm => sm.Warehouse);
        AddInclude(sm => sm.DestinationWarehouse);
        AddInclude(sm => sm.User);
        ApplyOrderByDescending(sm => sm.Date);
    }
}

// ==================== 4. STOCK MOVEMENTS BY DATE RANGE ====================

/// <summary>
/// Belirli bir tarih aralığındaki stok hareketleri
/// StartDate ve EndDate arasındaki hareketler (inclusive)
/// Tarihe göre azalan sıralanır (en yeni önce)
/// </summary>
public class StockMovementsByDateRangeSpecification : BaseSpecification<StockMovement>
{
    public StockMovementsByDateRangeSpecification(DateTime startDate, DateTime endDate)
        : base(sm => sm.Date >= startDate && sm.Date <= endDate)
    {
        AddInclude(sm => sm.Product);
        AddInclude("Product.Unit");
        AddInclude(sm => sm.Warehouse);
        AddInclude(sm => sm.DestinationWarehouse);
        AddInclude(sm => sm.User);
        ApplyOrderByDescending(sm => sm.Date);
    }
}

// ==================== 5. TRANSFER MOVEMENTS ONLY ====================

/// <summary>
/// Sadece Transfer (depolar arası) hareketleri
/// MovementType = Transfer olan kayıtlar
/// Transfer işlemlerinde her iki depo bilgisi de eager load edilir
/// Tarihe göre azalan sıralanır
/// </summary>
public class TransferMovementsSpecification : BaseSpecification<StockMovement>
{
    public TransferMovementsSpecification()
        : base(sm => sm.MovementType == MovementType.Transfer)
    {
        AddInclude(sm => sm.Product);
        AddInclude("Product.Unit");
        AddInclude(sm => sm.Warehouse);              // Kaynak depo
        AddInclude(sm => sm.DestinationWarehouse);   // Hedef depo
        AddInclude(sm => sm.User);
        ApplyOrderByDescending(sm => sm.Date);
    }
}

// ==================== 6. STOCK MOVEMENTS BY TYPE ====================

/// <summary>
/// Belirli bir hareket tipine göre filtreleme
/// MovementType (In, Out, Transfer, Adjustment, Return) ile filtreleme
/// Tarihe göre azalan sıralanır
/// </summary>
public class StockMovementsByTypeSpecification : BaseSpecification<StockMovement>
{
    public StockMovementsByTypeSpecification(MovementType movementType)
        : base(sm => sm.MovementType == movementType)
    {
        AddInclude(sm => sm.Product);
        AddInclude("Product.Unit");
        AddInclude(sm => sm.Warehouse);
        AddInclude(sm => sm.DestinationWarehouse);
        AddInclude(sm => sm.User);
        ApplyOrderByDescending(sm => sm.Date);
    }
}

// ==================== 7. RECENT STOCK MOVEMENTS ====================

/// <summary>
/// Son N gündeki stok hareketleri
/// Belirtilen gün sayısı kadar geriye giderek hareketleri getirir
/// Tarihe göre azalan sıralanır (en yeni önce)
/// </summary>
public class RecentStockMovementsSpecification : BaseSpecification<StockMovement>
{
    public RecentStockMovementsSpecification(int days)
        : base(sm => sm.Date >= DateTime.UtcNow.AddDays(-days))
    {
        AddInclude(sm => sm.Product);
        AddInclude("Product.Unit");
        AddInclude(sm => sm.Warehouse);
        AddInclude(sm => sm.DestinationWarehouse);
        AddInclude(sm => sm.User);
        ApplyOrderByDescending(sm => sm.Date);
    }
}

// ==================== 8. STOCK MOVEMENTS WITH PAGING ====================

/// <summary>
/// Sayfalanmış stok hareketleri listesi
/// Tüm stok hareketlerini sayfalama ile getirir
/// Tarihe göre azalan sıralanır (en yeni önce)
/// </summary>
public class StockMovementsWithPagingSpecification : BaseSpecification<StockMovement>
{
    public StockMovementsWithPagingSpecification(int pageNumber, int pageSize)
    {
        AddInclude(sm => sm.Product);
        AddInclude("Product.Unit");
        AddInclude(sm => sm.Warehouse);
        AddInclude(sm => sm.DestinationWarehouse);
        AddInclude(sm => sm.User);
        ApplyOrderByDescending(sm => sm.Date);
        // Bug fix: ApplyPaging(pageNumber, pageSize) skip=pageNumber demek, yanlış.
        // ApplyPagingWithPageNumber pageNumber'ı doğru offset'e (page-1)*pageSize çevirir.
        ApplyPagingWithPageNumber(pageNumber, pageSize);
    }
}

// ==================== 9. STOCK MOVEMENTS BY PRODUCT AND WAREHOUSE ====================

/// <summary>
/// Belirli bir ürün ve depo kombinasyonuna ait stok hareketleri
/// Hem Product hem Warehouse filtresi (Composite specification alternatifi)
/// Tarihe göre azalan sıralanır
/// </summary>
public class StockMovementsByProductAndWarehouseSpecification : BaseSpecification<StockMovement>
{
    public StockMovementsByProductAndWarehouseSpecification(int productId, int warehouseId)
        : base(sm => sm.ProductId == productId &&
                     (sm.WarehouseId == warehouseId || sm.DestinationWarehouseId == warehouseId))
    {
        AddInclude(sm => sm.Product);
        AddInclude("Product.Unit");
        AddInclude(sm => sm.Warehouse);
        AddInclude(sm => sm.DestinationWarehouse);
        AddInclude(sm => sm.User);
        ApplyOrderByDescending(sm => sm.Date);
    }
}
