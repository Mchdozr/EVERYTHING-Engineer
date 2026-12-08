using AutoMapper;
using EstokDemo.Application.DTOs;
using EstokDemo.Application.Services;
using EstokDemo.Core.Domain.ValueObjects;
using EstokDemo.Core.Entities;
using EstokDemo.Core.Interfaces;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace EstokDemo.Tests.Unit.Application.Services;

public class SalesOrderServiceTests
{
    private readonly Mock<ISalesOrderRepository> _orderRepo = new();
    private readonly Mock<ICustomerRepository> _customerRepo = new();
    private readonly Mock<IProductRepository> _productRepo = new();
    private readonly Mock<IUserRepository> _userRepo = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<IMapper> _mapper = new();
    private readonly Mock<INotificationService> _notificationService = new();

    private SalesOrderService CreateService()
    {
        _notificationService
            .Setup(n => n.CreateSalesOrderConfirmedNotificationAsync(It.IsAny<string>(), It.IsAny<string>()))
            .Returns(Task.CompletedTask);
        return new(
            _orderRepo.Object, _customerRepo.Object, _productRepo.Object,
            _userRepo.Object, _unitOfWork.Object, _mapper.Object,
            _notificationService.Object,
            NullLogger<SalesOrderService>.Instance);
    }

    private static Product CreateProductWithStock(int id, int warehouseId, int quantity)
    {
        var product = new Product
        {
            Id = id,
            Code = ProductCode.Create($"P-{id:D3}"),
            Name = $"Product {id}",
            CategoryId = 1,
            UnitPrice = Money.CreateTurkishLira(50),
            IsActive = true
        };
        product.ReceiveStock(warehouseId, quantity);
        return product;
    }

    private static SalesOrder CreateDraftOrder(int id, int warehouseId, params (int productId, int qty)[] items)
    {
        var order = new SalesOrder
        {
            Id = id,
            OrderNumber = $"ORD-{id:D5}",
            CustomerId = 1,
            WarehouseId = warehouseId,
            CreatedByUserId = 1,
            Status = OrderStatus.Draft
        };
        foreach (var (pid, qty) in items)
        {
            order.Items.Add(new SalesOrderItem
            {
                ProductId = pid,
                ProductName = $"Product {pid}",
                ProductCode = $"P-{pid:D3}",
                Quantity = qty,
                UnitPrice = 50
            });
        }
        return order;
    }

    // ==================== Confirm ====================

    [Fact]
    public async Task ConfirmOrderAsync_DraftOrder_ShouldReserveStock()
    {
        const int warehouseId = 1;
        var product = CreateProductWithStock(10, warehouseId, 100);
        var order = CreateDraftOrder(1, warehouseId, (10, 30));
        order.Items.First(i => i.ProductId == 10).Product = product;

        _orderRepo.Setup(r => r.GetByIdWithItemsAsync(1)).ReturnsAsync(order);

        await CreateService().ConfirmOrderAsync(1, 1);

        Assert.Equal(OrderStatus.Confirmed, order.Status);
        Assert.Equal(30, product.StockLevels.First().ReservedQuantity);
        Assert.Equal(100, product.StockLevels.First().Quantity);
        Assert.Equal(70, product.StockLevels.First().AvailableQuantity);
    }

    [Fact]
    public async Task ConfirmOrderAsync_InsufficientStock_ShouldThrowAndNotMutate()
    {
        const int warehouseId = 1;
        var product = CreateProductWithStock(10, warehouseId, 20);
        var order = CreateDraftOrder(2, warehouseId, (10, 50));
        order.Items.First(i => i.ProductId == 10).Product = product;

        _orderRepo.Setup(r => r.GetByIdWithItemsAsync(2)).ReturnsAsync(order);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateService().ConfirmOrderAsync(2, 1));

        // Sipariş Draft kalmalı, rezervasyon açılmamalı
        Assert.Equal(OrderStatus.Draft, order.Status);
        Assert.Equal(0, product.StockLevels.First().ReservedQuantity);
    }

    [Fact]
    public async Task ConfirmOrderAsync_PartiallyInsufficient_ShouldNotReserveAnything()
    {
        // Atomik check: bir item yetersiz olsa bile diğer item'lar rezerve edilmemeli
        const int warehouseId = 1;
        var p1 = CreateProductWithStock(10, warehouseId, 100);
        var p2 = CreateProductWithStock(20, warehouseId, 5);
        var order = CreateDraftOrder(3, warehouseId, (10, 50), (20, 10));
        order.Items.First(i => i.ProductId == 10).Product = p1;
        order.Items.First(i => i.ProductId == 20).Product = p2;

        _orderRepo.Setup(r => r.GetByIdWithItemsAsync(3)).ReturnsAsync(order);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateService().ConfirmOrderAsync(3, 1));

        Assert.Equal(0, p1.StockLevels.First().ReservedQuantity);
        Assert.Equal(0, p2.StockLevels.First().ReservedQuantity);
    }

    [Fact]
    public async Task ConfirmOrderAsync_NoWarehouseId_ShouldThrow()
    {
        var order = new SalesOrder
        {
            Id = 4,
            OrderNumber = "ORD-00004",
            CustomerId = 1,
            WarehouseId = null,
            Status = OrderStatus.Draft
        };
        order.Items.Add(new SalesOrderItem { ProductId = 10, Quantity = 5, UnitPrice = 50 });

        _orderRepo.Setup(r => r.GetByIdWithItemsAsync(4)).ReturnsAsync(order);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateService().ConfirmOrderAsync(4, 1));

        _productRepo.Verify(r => r.GetByIdAsync(It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public async Task ConfirmOrderAsync_AlreadyConfirmed_ShouldThrow()
    {
        const int warehouseId = 1;
        var product = CreateProductWithStock(10, warehouseId, 100);
        var order = CreateDraftOrder(5, warehouseId, (10, 10));
        order.Items.First(i => i.ProductId == 10).Product = product;
        order.Confirm();

        _orderRepo.Setup(r => r.GetByIdWithItemsAsync(5)).ReturnsAsync(order);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateService().ConfirmOrderAsync(5, 1));
    }

    [Fact]
    public async Task ConfirmOrderAsync_OrderNotFound_ShouldThrow()
    {
        _orderRepo.Setup(r => r.GetByIdWithItemsAsync(404)).ReturnsAsync((SalesOrder?)null);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateService().ConfirmOrderAsync(404, 1));
    }

    // ==================== Cancel ====================

    [Fact]
    public async Task CancelOrderAsync_ConfirmedOrder_ShouldReleaseReservation()
    {
        const int warehouseId = 1;
        var product = CreateProductWithStock(10, warehouseId, 100);
        product.ReserveStock(warehouseId, 30, "Manual setup");

        var order = CreateDraftOrder(6, warehouseId, (10, 30));
        order.Items.First(i => i.ProductId == 10).Product = product;
        order.Confirm();

        _orderRepo.Setup(r => r.GetByIdWithItemsAsync(6)).ReturnsAsync(order);

        await CreateService().CancelOrderAsync(6);

        Assert.Equal(OrderStatus.Cancelled, order.Status);
        Assert.Equal(0, product.StockLevels.First().ReservedQuantity);
        Assert.Equal(100, product.StockLevels.First().Quantity);
    }

    [Fact]
    public async Task CancelOrderAsync_DraftOrder_ShouldNotTouchStock()
    {
        const int warehouseId = 1;
        var product = CreateProductWithStock(10, warehouseId, 100);
        var order = CreateDraftOrder(7, warehouseId, (10, 30));
        order.Items.First(i => i.ProductId == 10).Product = product;

        _orderRepo.Setup(r => r.GetByIdWithItemsAsync(7)).ReturnsAsync(order);

        await CreateService().CancelOrderAsync(7);

        Assert.Equal(OrderStatus.Cancelled, order.Status);
        // Draft iken iptal: rezervasyon hiç açılmamış, hiçbir update çağrılmamalı.
        Assert.Equal(0, product.StockLevels.First().ReservedQuantity);
        _productRepo.Verify(r => r.UpdateAsync(It.IsAny<Product>()), Times.Never);
    }

    [Theory]
    [InlineData(true, 1, false)]   // kendi taslağı → iptal edilebilir
    [InlineData(true, 2, true)]    // başkasının taslağı → yasak
    [InlineData(false, 1, true)]   // kendi ama onaylı → yasak
    public async Task CancelOrderAsync_SalesRole_OnlyOwnDraft(bool draft, int creatorId, bool forbidden)
    {
        // GÜV-05: Satış rolü başkasının onaylı siparişini iptal edebiliyordu.
        const int warehouseId = 1;
        var product = CreateProductWithStock(10, warehouseId, 100);
        var order = CreateDraftOrder(11, warehouseId, (10, 5));
        order.CreatedByUserId = creatorId;
        order.Items.First().Product = product;
        if (!draft)
        {
            order.Confirm();
            product.ReserveStock(warehouseId, 5, "Sipariş rezervasyonu");
        }
        _orderRepo.Setup(r => r.GetByIdWithItemsAsync(11)).ReturnsAsync(order);

        var act = () => CreateService().CancelOrderAsync(11, ownDraftOnlyUserId: 1);

        if (forbidden)
        {
            await Assert.ThrowsAsync<UnauthorizedAccessException>(act);
            Assert.NotEqual(OrderStatus.Cancelled, order.Status);
        }
        else
        {
            await act();
            Assert.Equal(OrderStatus.Cancelled, order.Status);
        }
    }

    [Fact]
    public async Task CancelOrderAsync_InvoicedOrder_ShouldThrow()
    {
        const int warehouseId = 1;
        var order = CreateDraftOrder(8, warehouseId, (10, 5));
        order.Confirm();
        order.MarkAsInvoiced();

        _orderRepo.Setup(r => r.GetByIdWithItemsAsync(8)).ReturnsAsync(order);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateService().CancelOrderAsync(8));
    }

    [Fact]
    public async Task CancelOrderAsync_PartiallyConsumedReservation_ShouldStillCancelViaClamp()
    {
        // Arrange — siparişin 30 rezervasyonu vardı ama (hatalı/legacy bir akışla) yalnızca 10 kaldı.
        // Clamp olmasaydı ReleaseReservation(30) "Rezerve miktar yetersiz" fırlatır, iptal çıkmaza girerdi.
        const int warehouseId = 1;
        var product = CreateProductWithStock(10, warehouseId, 100);
        product.ReserveStock(warehouseId, 10, "Kalan rezervasyon (degrade veri)");

        var order = CreateDraftOrder(9, warehouseId, (10, 30));
        order.Items.First(i => i.ProductId == 10).Product = product;
        order.Confirm();

        _orderRepo.Setup(r => r.GetByIdWithItemsAsync(9)).ReturnsAsync(order);

        // Act — iptal her zaman mümkün olmalı
        await CreateService().CancelOrderAsync(9);

        // Assert — Math.Min(30, 10) = 10 release; negatife düşmez, exception yok
        Assert.Equal(OrderStatus.Cancelled, order.Status);
        Assert.Equal(0, product.StockLevels.First().ReservedQuantity);
        Assert.Equal(100, product.StockLevels.First().Quantity);
    }

    [Fact]
    public async Task CancelOrderAsync_MultipleLinesSameProduct_ShouldReleaseAggregatedTotalOnce()
    {
        // Arrange — aynı ürün iki satırda (20 + 15 = 35 toplam). Rezervasyon 35.
        // Satır-bazlı release aynı StockLevel'i iki kez okuyup aşırı release ederdi; aggregate ile tek-kez doğru.
        const int warehouseId = 1;
        var product = CreateProductWithStock(10, warehouseId, 100);
        product.ReserveStock(warehouseId, 35, "Sipariş onayı (aggregate)");

        var order = CreateDraftOrder(11, warehouseId, (10, 20), (10, 15));
        foreach (var item in order.Items)
            item.Product = product;
        order.Confirm();

        _orderRepo.Setup(r => r.GetByIdWithItemsAsync(11)).ReturnsAsync(order);

        // Act
        await CreateService().CancelOrderAsync(11);

        // Assert — toplam 35 rezervasyon tam olarak serbest bırakıldı (over-release yok)
        Assert.Equal(OrderStatus.Cancelled, order.Status);
        Assert.Equal(0, product.StockLevels.First().ReservedQuantity);
        Assert.Equal(100, product.StockLevels.First().Quantity);
        // Aggregate sonrası ürün başına tek kez UpdateAsync (iki satır olsa da bir kez)
        _productRepo.Verify(r => r.UpdateAsync(product), Times.Once);
    }

    // ==================== Create ====================

    [Fact]
    public async Task CreateOrderAsync_NonExistentCustomer_ShouldThrow()
    {
        var dto = new CreateSalesOrderDto
        {
            CustomerId = 999,
            WarehouseId = 1,
            Items = new List<CreateSalesOrderItemDto>
            {
                new() { ProductId = 10, Quantity = 5, UnitPrice = 50 }
            }
        };

        _customerRepo.Setup(r => r.ExistsAsync(999)).ReturnsAsync(false);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateService().CreateOrderAsync(dto, userId: 1));
    }
}
