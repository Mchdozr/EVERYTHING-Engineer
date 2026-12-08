using EstokDemo.Core.Entities;

namespace EstokDemo.Application.DTOs;

public sealed class DashboardSummaryDto
{
    public int? ProductCount { get; set; }
    public int? WarehouseCount { get; set; }
    public int? CategoryCount { get; set; }
    public DashboardLowStockDto? LowStock { get; set; }
    public IReadOnlyList<DashboardStockMovementDto>? RecentMovements { get; set; }
    public IReadOnlyList<DashboardWarehouseMovementDto>? WarehouseMovements { get; set; }
}

public sealed class DashboardLowStockDto
{
    public int TotalCount { get; set; }
    public IReadOnlyList<DashboardLowStockItemDto> Items { get; set; } = [];
}

public sealed class DashboardLowStockItemDto
{
    public int ProductId { get; set; }
    public string ProductCode { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string? CategoryName { get; set; }
    public int? WarehouseId { get; set; }
    public decimal CurrentStock { get; set; }
    public decimal MinStockLevel { get; set; }
}

public sealed class DashboardStockMovementDto
{
    public int Id { get; set; }
    public string? ProductName { get; set; }
    public string? WarehouseName { get; set; }
    public MovementType MovementType { get; set; }
    public decimal Quantity { get; set; }
    public DateTime Date { get; set; }
}

public sealed class DashboardWarehouseMovementDto
{
    public int WarehouseId { get; set; }
    public string WarehouseName { get; set; } = string.Empty;
    public decimal Inbound { get; set; }
    public decimal Outbound { get; set; }
}
