using EstokDemo.Core.Entities;
using Xunit;

namespace EstokDemo.Tests.Unit.Domain.Entities;

public class SalesOrderTests
{
    private static SalesOrder CreateConfirmedOrder()
    {
        var order = new SalesOrder
        {
            Id = 1,
            OrderNumber = "ORD-00001",
            CustomerId = 1,
            WarehouseId = 1,
            CreatedByUserId = 1,
            Status = OrderStatus.Draft
        };
        order.Items.Add(new SalesOrderItem
        {
            ProductId = 10,
            ProductName = "Product 10",
            ProductCode = "P-010",
            Quantity = 5,
            UnitPrice = 50
        });
        order.Confirm();
        return order;
    }

    // ==================== RevertToConfirmed ====================

    [Fact]
    public void RevertToConfirmed_FromInvoiced_ShouldSetConfirmed()
    {
        // Arrange — sipariş faturalanmış durumda
        var order = CreateConfirmedOrder();
        order.MarkAsInvoiced();
        Assert.Equal(OrderStatus.Invoiced, order.Status);

        // Act
        order.RevertToConfirmed();

        // Assert — fatura iptalinde sipariş tekrar faturalanabilir hale dönmeli
        Assert.Equal(OrderStatus.Confirmed, order.Status);
        Assert.NotNull(order.UpdatedAt);
    }

    [Fact]
    public void RevertToConfirmed_FromConfirmed_ShouldThrow()
    {
        // Arrange — henüz faturalanmamış (Confirmed) sipariş
        var order = CreateConfirmedOrder();

        // Act & Assert — yalnızca Invoiced→Confirmed geçişine izin verilir
        Assert.Throws<InvalidOperationException>(() => order.RevertToConfirmed());
    }

    [Fact]
    public void RevertToConfirmed_FromDraft_ShouldThrow()
    {
        // Arrange
        var order = new SalesOrder
        {
            Id = 2,
            OrderNumber = "ORD-00002",
            CustomerId = 1,
            WarehouseId = 1,
            Status = OrderStatus.Draft
        };

        // Act & Assert
        Assert.Throws<InvalidOperationException>(() => order.RevertToConfirmed());
    }

    [Fact]
    public void RevertToConfirmed_FromCancelled_ShouldThrow()
    {
        // Arrange — Confirmed → Cancelled
        var order = CreateConfirmedOrder();
        order.Cancel();
        Assert.Equal(OrderStatus.Cancelled, order.Status);

        // Act & Assert
        Assert.Throws<InvalidOperationException>(() => order.RevertToConfirmed());
    }

    [Fact]
    public void RevertedOrder_CanBeMarkedAsInvoicedAgain()
    {
        // Arrange — Invoiced → Confirmed (revert)
        var order = CreateConfirmedOrder();
        order.MarkAsInvoiced();
        order.RevertToConfirmed();

        // Act — geri dönen sipariş yeniden faturalanabilmeli (eski çıkmazın çözümü)
        order.MarkAsInvoiced();

        // Assert
        Assert.Equal(OrderStatus.Invoiced, order.Status);
    }
}
