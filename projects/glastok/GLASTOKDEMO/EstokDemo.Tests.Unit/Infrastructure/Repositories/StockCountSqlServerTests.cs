using EstokDemo.Application.Services;
using EstokDemo.Core.Domain.Events;
using EstokDemo.Core.Domain.Services;
using EstokDemo.Core.Domain.ValueObjects;
using EstokDemo.Core.Entities;
using EstokDemo.Infrastructure.Data;
using EstokDemo.Infrastructure.Events;
using EstokDemo.Infrastructure.Repositories;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace EstokDemo.Tests.Unit.Infrastructure.Repositories;

/// <summary>
/// FON-14: fiziksel sayım rezerve miktarın altında çıkınca sayım reddediliyordu ("Yetersiz
/// kullanılabilir stok") ve sistem gerçeklikten kopuyordu. Artık sayım kaydedilir, rezervasyon
/// korunur ve etkilenen onaylı sipariş bildirilir. <c>ESTOK_TEST_SQLSERVER</c> verilmezse atlanır.
/// </summary>
public sealed class StockCountSqlServerTests
{
    private static string? ServerConnection => Environment.GetEnvironmentVariable("ESTOK_TEST_SQLSERVER");

    [Fact]
    public async Task CountBelowReserved_IsRecorded_AndAffectedOrderIsReported()
    {
        if (string.IsNullOrWhiteSpace(ServerConnection))
            return;

        var builder = new SqlConnectionStringBuilder(ServerConnection)
        {
            InitialCatalog = $"EstokStockCount_{Guid.NewGuid():N}"[..40]
        };
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(builder.ConnectionString)
            .Options;

        await using (var setup = new ApplicationDbContext(options))
        {
            await setup.Database.MigrateAsync();
        }

        try
        {
            int productId, warehouseId;
            await using (var seed = new ApplicationDbContext(options))
            {
                var userId = await seed.Users.Select(u => u.Id).FirstAsync();
                var category = new Category { Name = "Sayım" };
                var warehouse = new Warehouse { Name = "Sayım Deposu" };
                var customer = new Customer { Name = "Sayım Müşterisi" };
                var product = new Product
                {
                    Code = "SYM-1",
                    Name = "Sayılan Ürün",
                    Category = category,
                    UnitPrice = Money.CreateTurkishLira(10m),
                    MinStockLevel = 0
                };
                seed.AddRange(category, warehouse, customer, product);
                await seed.SaveChangesAsync();
                (productId, warehouseId) = (product.Id, warehouse.Id);

                // 10 adet stok; 8'i onaylı siparişe ayrılmış.
                product.ReceiveStock(warehouseId, 10);
                product.ReserveStock(warehouseId, 8);
                seed.SalesOrders.Add(new SalesOrder
                {
                    OrderNumber = "SIP-2026-00001",
                    CustomerId = customer.Id,
                    WarehouseId = warehouseId,
                    CreatedByUserId = userId,
                    Status = OrderStatus.Confirmed,
                    Items =
                    {
                        new SalesOrderItem
                        {
                            ProductId = productId,
                            ProductCode = "SYM-1",
                            ProductName = "Sayılan Ürün",
                            Quantity = 8,
                            UnitPrice = 10m
                        }
                    }
                });
                await seed.SaveChangesAsync();
            }

            var dispatched = new List<IDomainEvent>();
            await using (var context = new ApplicationDbContext(options))
            {
                var dispatcher = new Mock<IDomainEventDispatcher>();
                dispatcher
                    .Setup(d => d.DispatchAsync(It.IsAny<IDomainEvent>(), It.IsAny<CancellationToken>()))
                    .Callback<IDomainEvent, CancellationToken>((domainEvent, _) => dispatched.Add(domainEvent))
                    .Returns(Task.CompletedTask);
                var service = new InventoryService(
                    new ProductRepository(context),
                    new StockMovementRepository(context),
                    new WarehouseRepository(context),
                    new UnitOfWork(context, dispatcher.Object, NullLogger<UnitOfWork>.Instance));

                // Sayımda 5 çıktı (rezerve 8'in altında).
                var result = await service.AdjustStockAsync(productId, warehouseId, 5, null, "Yıl sonu sayımı");
                Assert.True(result.Success, result.ErrorMessage);
            }

            await using (var check = new ApplicationDbContext(options))
            {
                var level = await check.StockLevels.SingleAsync(l => l.ProductId == productId && l.WarehouseId == warehouseId);
                Assert.Equal((5, 8), (level.Quantity, level.ReservedQuantity));
                var adjustment = await check.StockMovements.SingleAsync(m => m.MovementType == MovementType.Adjustment);
                Assert.Equal((5, -5), (adjustment.Quantity, adjustment.QuantityDelta));
            }

            var shortage = Assert.Single(dispatched.OfType<StockCountShortageEvent>());
            Assert.Equal(3, shortage.Shortage);

            // Bildirim: etkilenen onaylı sipariş listelenir.
            string? message = null;
            var notifications = new Mock<INotificationService>();
            notifications
                .Setup(n => n.CreateSystemNotificationAsync(It.IsAny<string>(), It.IsAny<string>()))
                .Callback<string, string>((_, text) => message = text)
                .Returns(Task.CompletedTask);
            await using (var context = new ApplicationDbContext(options))
            {
                await new StockCountShortageEventHandler(
                        new SalesOrderRepository(context),
                        new WarehouseRepository(context),
                        notifications.Object,
                        NullLogger<StockCountShortageEventHandler>.Instance)
                    .HandleAsync(shortage);
            }

            Assert.NotNull(message);
            Assert.Contains("SIP-2026-00001", message);
            Assert.Contains("eksik 3", message);
            Assert.Contains("Sayım Deposu", message);
        }
        finally
        {
            await using var cleanup = new ApplicationDbContext(options);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }
}
