using AutoMapper;
using EstokDemo.Application.DTOs;
using EstokDemo.Application.Services;
using EstokDemo.Core.Domain.ValueObjects;
using EstokDemo.Core.Entities;
using EstokDemo.Core.Interfaces;
using Moq;
using Xunit;

namespace EstokDemo.Tests.Unit.Application.Services;

public class InvoiceServiceTests
{
    private readonly Mock<IInvoiceRepository> _invoiceRepo = new();
    private readonly Mock<ISalesOrderRepository> _orderRepo = new();
    private readonly Mock<ICustomerRepository> _customerRepo = new();
    private readonly Mock<IProductRepository> _productRepo = new();
    private readonly Mock<IStockMovementRepository> _stockMovementRepo = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<IMapper> _mapper = new();
    private readonly Mock<IIdempotencyRepository> _idempotencyRepo = new();
    private readonly Mock<ICompanyProfileRepository> _companyProfileRepo = new();

    private InvoiceService CreateService() => new(
        _invoiceRepo.Object, _orderRepo.Object, _customerRepo.Object,
        _productRepo.Object, _stockMovementRepo.Object, _unitOfWork.Object, _mapper.Object, _idempotencyRepo.Object,
        _companyProfileRepo.Object);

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

    private static Invoice CreateIssuedInvoice(int id, int warehouseId, params (int productId, int qty)[] items)
    {
        var invoice = new Invoice
        {
            Id = id,
            InvoiceNumber = $"INV-{id:D5}",
            CustomerId = 1,
            WarehouseId = warehouseId,
            CreatedByUserId = 1,
            Status = InvoiceStatus.Draft
        };
        foreach (var (pid, qty) in items)
        {
            invoice.Items.Add(new InvoiceItem
            {
                ProductId = pid,
                ProductName = $"Product {pid}",
                ProductCode = $"P-{pid:D3}",
                Quantity = qty,
                UnitPrice = 50
            });
        }
        invoice.Issue();
        return invoice;
    }

    // ==================== Cancel ====================

    [Fact]
    public async Task CancelInvoiceAsync_IssuedInvoice_ShouldRestoreStock()
    {
        // Arrange
        const int warehouseId = 1;
        const int productId = 10;
        const int initialStock = 100;
        const int invoiceQty = 30;

        var product = CreateProductWithStock(productId, warehouseId, initialStock);
        // Faturanın gerçekten düşmesi senaryosu: faturayı simüle et — stoğu manuel düş.
        product.IssueStock(warehouseId, invoiceQty, "Test fatura");
        Assert.Equal(initialStock - invoiceQty, product.StockLevels.First().Quantity);

        var invoice = CreateIssuedInvoice(99, warehouseId, (productId, invoiceQty));
        // Repository GetByIdWithItemsAsync artık StockLevels dahil Product navigation property'yi yüklüyor (N+1 fix).
        invoice.Items.First(i => i.ProductId == productId).Product = product;

        _invoiceRepo.Setup(r => r.GetByIdWithItemsAsync(99)).ReturnsAsync(invoice);

        // Act
        await CreateService().CancelInvoiceAsync(99);

        // Assert: stok geri yüklendi
        Assert.Equal(initialStock, product.StockLevels.First().Quantity);
        Assert.Equal(InvoiceStatus.Cancelled, invoice.Status);
        _stockMovementRepo.Verify(r => r.AddAsync(It.Is<StockMovement>(
            m => m.ProductId == productId && m.Quantity == invoiceQty && m.MovementType == MovementType.Return
        )), Times.Once);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CancelInvoiceAsync_DraftInvoice_ShouldThrowAndNotTouchStock()
    {
        // Arrange — Draft fatura (Issue çağrılmamış)
        var invoice = new Invoice
        {
            Id = 1,
            InvoiceNumber = "INV-00001",
            CustomerId = 1,
            WarehouseId = 1,
            Status = InvoiceStatus.Draft
        };
        invoice.Items.Add(new InvoiceItem { ProductId = 10, Quantity = 5, UnitPrice = 50 });

        _invoiceRepo.Setup(r => r.GetByIdWithItemsAsync(1)).ReturnsAsync(invoice);

        // Act & Assert
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateService().CancelInvoiceAsync(1));

        _productRepo.Verify(r => r.GetByIdAsync(It.IsAny<int>()), Times.Never);
        _stockMovementRepo.Verify(r => r.AddAsync(It.IsAny<StockMovement>()), Times.Never);
    }

    [Fact]
    public async Task CancelInvoiceAsync_AlreadyCancelled_ShouldThrow()
    {
        // Arrange
        var invoice = CreateIssuedInvoice(2, warehouseId: 1, (10, 5));
        invoice.Cancel();

        _invoiceRepo.Setup(r => r.GetByIdWithItemsAsync(2)).ReturnsAsync(invoice);

        // Act & Assert
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateService().CancelInvoiceAsync(2));
    }

    [Fact]
    public async Task CancelInvoiceAsync_InvoiceNotFound_ShouldThrow()
    {
        _invoiceRepo.Setup(r => r.GetByIdWithItemsAsync(404)).ReturnsAsync((Invoice?)null);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateService().CancelInvoiceAsync(404));
    }

    [Fact]
    public async Task CancelInvoiceAsync_MultipleItems_ShouldRestoreEachItem()
    {
        // Arrange
        const int warehouseId = 1;
        var p1 = CreateProductWithStock(10, warehouseId, 100);
        var p2 = CreateProductWithStock(20, warehouseId, 50);

        // Stoktan düşülmüş olduğunu simüle et
        p1.IssueStock(warehouseId, 10, "Test");
        p2.IssueStock(warehouseId, 5, "Test");

        var invoice = CreateIssuedInvoice(3, warehouseId, (10, 10), (20, 5));
        // Navigation property'leri set et (N+1 fix sonrası repository yüklediği gibi).
        invoice.Items.First(i => i.ProductId == 10).Product = p1;
        invoice.Items.First(i => i.ProductId == 20).Product = p2;

        _invoiceRepo.Setup(r => r.GetByIdWithItemsAsync(3)).ReturnsAsync(invoice);

        // Act
        await CreateService().CancelInvoiceAsync(3);

        // Assert
        Assert.Equal(100, p1.StockLevels.First().Quantity);
        Assert.Equal(50, p2.StockLevels.First().Quantity);
        _stockMovementRepo.Verify(r => r.AddAsync(It.IsAny<StockMovement>()), Times.Exactly(2));
    }

    [Fact]
    public async Task CancelInvoiceAsync_WithoutWarehouseId_ShouldOnlyChangeStatus()
    {
        // Arrange — Invoice.Issue() WarehouseId zorunluluğunu kontrol etmiyor (servis kontrol ediyor),
        // bu yüzden teorik olarak WarehouseId=null bir Issued faturanın olabileceği bir veri tutarsızlığı
        // senaryosu kurguluyoruz. Servis bu durumda iade yapmamalı.
        var invoice = new Invoice
        {
            Id = 4,
            InvoiceNumber = "INV-00004",
            CustomerId = 1,
            WarehouseId = null,
            Status = InvoiceStatus.Draft
        };
        invoice.Items.Add(new InvoiceItem { ProductId = 10, Quantity = 5, UnitPrice = 50 });
        invoice.Issue();

        _invoiceRepo.Setup(r => r.GetByIdWithItemsAsync(4)).ReturnsAsync(invoice);

        // Act
        await CreateService().CancelInvoiceAsync(4);

        // Assert
        Assert.Equal(InvoiceStatus.Cancelled, invoice.Status);
        _productRepo.Verify(r => r.GetByIdAsync(It.IsAny<int>()), Times.Never);
        _stockMovementRepo.Verify(r => r.AddAsync(It.IsAny<StockMovement>()), Times.Never);
    }

    // ==================== Issue ====================

    [Fact]
    public async Task IssueInvoiceAsync_DraftInvoice_ShouldDecreaseStockAndCreateSaleMovement()
    {
        const int warehouseId = 1;
        const int productId = 10;

        var product = CreateProductWithStock(productId, warehouseId, 100);

        var invoice = new Invoice
        {
            Id = 5,
            InvoiceNumber = "INV-00005",
            CustomerId = 1,
            WarehouseId = warehouseId,
            CreatedByUserId = 1,
            Status = InvoiceStatus.Draft
        };
        invoice.Items.Add(new InvoiceItem { ProductId = productId, Quantity = 25, UnitPrice = 50, Product = product });

        _invoiceRepo.Setup(r => r.GetByIdWithItemsAsync(5)).ReturnsAsync(invoice);

        await CreateService().IssueInvoiceAsync(5);

        Assert.Equal(InvoiceStatus.Issued, invoice.Status);
        Assert.Equal(75, product.StockLevels.First().Quantity);
        _stockMovementRepo.Verify(r => r.AddAsync(It.Is<StockMovement>(
            m => m.MovementType == MovementType.Sale && m.Quantity == 25
        )), Times.Once);
    }

    [Fact]
    public async Task IssueInvoiceAsync_WithoutWarehouseId_ShouldThrow()
    {
        var invoice = new Invoice
        {
            Id = 6,
            InvoiceNumber = "INV-00006",
            CustomerId = 1,
            WarehouseId = null,
            Status = InvoiceStatus.Draft
        };
        invoice.Items.Add(new InvoiceItem { ProductId = 10, Quantity = 5, UnitPrice = 50 });

        _invoiceRepo.Setup(r => r.GetByIdWithItemsAsync(6)).ReturnsAsync(invoice);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateService().IssueInvoiceAsync(6));
    }

    [Fact]
    public async Task CreateInvoiceAsync_WithoutWarehouseId_ShouldThrow()
    {
        // Batch 6 fix#4 — sunucu depoyu zorunlu tutuyor (QuickSale UI bunu hizaladi).
        // Bu test sunucu kuralinin yanlislikla gevsetilmemesini kilitler.
        _customerRepo.Setup(r => r.ExistsAsync(1)).ReturnsAsync(true);

        var dto = new CreateInvoiceDto
        {
            CustomerId = 1,
            WarehouseId = null
        };

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateService().CreateInvoiceAsync(dto, userId: 1));
        Assert.Contains("Depo", ex.Message);
    }

    [Fact]
    public async Task CreateAndIssueInvoiceAsync_InsufficientStock_ShouldLeaveNoDraftOrNumber()
    {
        // UI-02: önceden taslak oluşturulup kesme başarısız olunca sahipsiz taslak ve numara boşluğu kalıyordu.
        const int warehouseId = 1;
        var product = CreateProductWithStock(30, warehouseId, 2);
        _customerRepo.Setup(r => r.ExistsAsync(1)).ReturnsAsync(true);
        _productRepo.Setup(r => r.GetByIdAsync(30)).ReturnsAsync(product);

        var dto = new CreateInvoiceDto
        {
            CustomerId = 1,
            WarehouseId = warehouseId,
            Items = { new CreateInvoiceItemDto { ProductId = 30, Quantity = 5, UnitPrice = 10, VatRate = 20 } }
        };

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateService().CreateAndIssueInvoiceAsync(dto, userId: 1));

        Assert.Contains("Yetersiz stok: Product 30", ex.Message);
        _invoiceRepo.Verify(r => r.GenerateInvoiceNumberAsync(), Times.Never);
        _invoiceRepo.Verify(r => r.AddAsync(It.IsAny<Invoice>()), Times.Never);
        _unitOfWork.Verify(u => u.RollbackTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWork.Verify(u => u.CommitTransactionAsync(It.IsAny<CancellationToken>()), Times.Never);
        Assert.Equal(2, product.StockLevels.First().Quantity);
    }

    [Fact]
    public async Task CreateAndIssueInvoiceAsync_ShouldCreateAndIssueInOneTransaction()
    {
        const int warehouseId = 1;
        var product = CreateProductWithStock(31, warehouseId, 10);
        Invoice? added = null;
        _customerRepo.Setup(r => r.ExistsAsync(1)).ReturnsAsync(true);
        _productRepo.Setup(r => r.GetByIdAsync(31)).ReturnsAsync(product);
        _invoiceRepo.Setup(r => r.GenerateInvoiceNumberAsync()).ReturnsAsync("FTR-2026-00009");
        _invoiceRepo.Setup(r => r.AddAsync(It.IsAny<Invoice>()))
            .Callback<Invoice>(i => added = i)
            .ReturnsAsync((Invoice i) => i);
        _mapper.Setup(m => m.Map<InvoiceDto>(It.IsAny<Invoice>())).Returns(new InvoiceDto());

        var dto = new CreateInvoiceDto
        {
            CustomerId = 1,
            WarehouseId = warehouseId,
            Items =
            {
                new CreateInvoiceItemDto { ProductId = 31, Quantity = 2, UnitPrice = 10, VatRate = 20 },
                new CreateInvoiceItemDto { ProductId = 31, Quantity = 1, UnitPrice = 10, VatRate = 20 }
            }
        };

        await CreateService().CreateAndIssueInvoiceAsync(dto, userId: 1);

        Assert.NotNull(added);
        Assert.Equal("FTR-2026-00009", added!.InvoiceNumber);
        Assert.Equal(InvoiceStatus.Issued, added.Status);
        Assert.Equal(7, product.StockLevels.First().Quantity);
        _stockMovementRepo.Verify(r => r.AddAsync(It.Is<StockMovement>(m => m.MovementType == MovementType.Sale)), Times.Exactly(2));
        _unitOfWork.Verify(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWork.Verify(u => u.CommitTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    private CreateInvoiceDto QuickSaleDto(int productId, int qty) => new()
    {
        CustomerId = 1,
        WarehouseId = 1,
        Items = { new CreateInvoiceItemDto { ProductId = productId, Quantity = qty, UnitPrice = 10, VatRate = 20 } }
    };

    [Fact]
    public async Task CreateAndIssueInvoiceAsync_SameIdempotencyKey_ReturnsFirstSaleWithoutSellingAgain()
    {
        // FON-06: ağ kopması sonrası tekrar gönderim ikinci satış açmamalı.
        var first = new Invoice { Id = 42, InvoiceNumber = "FTR-2026-00042" };
        _idempotencyRepo.Setup(r => r.FindAsync(1, "anahtar-123"))
            .ReturnsAsync(new IdempotencyRecord { UserId = 1, Key = "anahtar-123", ResultId = 42 });
        _invoiceRepo.Setup(r => r.GetByIdWithItemsAsync(42, It.IsAny<CancellationToken>())).ReturnsAsync(first);
        _mapper.Setup(m => m.Map<InvoiceDto>(first)).Returns(new InvoiceDto { Id = 42 });

        var result = await CreateService().CreateAndIssueInvoiceAsync(QuickSaleDto(30, 1), userId: 1, idempotencyKey: "anahtar-123");

        Assert.Equal(42, result.Id);
        _unitOfWork.Verify(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Never);
        _invoiceRepo.Verify(r => r.AddAsync(It.IsAny<Invoice>()), Times.Never);
    }

    [Fact]
    public async Task CreateAndIssueInvoiceAsync_WithKey_RecordsResultInSameTransaction()
    {
        var product = CreateProductWithStock(32, 1, 10);
        IdempotencyRecord? record = null;
        _customerRepo.Setup(r => r.ExistsAsync(1)).ReturnsAsync(true);
        _productRepo.Setup(r => r.GetByIdAsync(32)).ReturnsAsync(product);
        _invoiceRepo.Setup(r => r.GenerateInvoiceNumberAsync()).ReturnsAsync("FTR-2026-00010");
        _invoiceRepo.Setup(r => r.AddAsync(It.IsAny<Invoice>()))
            .Callback<Invoice>(i => i.Id = 77)
            .ReturnsAsync((Invoice i) => i);
        _idempotencyRepo.Setup(r => r.AddAsync(It.IsAny<IdempotencyRecord>())).Callback<IdempotencyRecord>(r => record = r);
        _mapper.Setup(m => m.Map<InvoiceDto>(It.IsAny<Invoice>())).Returns(new InvoiceDto());

        await CreateService().CreateAndIssueInvoiceAsync(QuickSaleDto(32, 2), userId: 1, idempotencyKey: "anahtar-456");

        Assert.NotNull(record);
        Assert.Equal(77, record!.ResultId);
        _unitOfWork.Verify(u => u.CommitTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateAndIssueInvoiceAsync_ConcurrentSameKey_ReturnsWinnersInvoice()
    {
        // Aynı anahtarla eşzamanlı ikinci istek birincil anahtar çakışması alır; kazananın faturası döner.
        var winner = new Invoice { Id = 55, InvoiceNumber = "FTR-2026-00055" };
        _idempotencyRepo.SetupSequence(r => r.FindAsync(1, "anahtar-789"))
            .ReturnsAsync((IdempotencyRecord?)null)
            .ReturnsAsync(new IdempotencyRecord { UserId = 1, Key = "anahtar-789", ResultId = 55 });
        _unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new Microsoft.EntityFrameworkCore.DbUpdateException("PK_IdempotencyRecords"));
        _invoiceRepo.Setup(r => r.GetByIdWithItemsAsync(55, It.IsAny<CancellationToken>())).ReturnsAsync(winner);
        _mapper.Setup(m => m.Map<InvoiceDto>(winner)).Returns(new InvoiceDto { Id = 55 });

        var result = await CreateService().CreateAndIssueInvoiceAsync(QuickSaleDto(33, 1), userId: 1, idempotencyKey: "anahtar-789");

        Assert.Equal(55, result.Id);
        _unitOfWork.Verify(u => u.RollbackTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
        _invoiceRepo.Verify(r => r.AddAsync(It.IsAny<Invoice>()), Times.Never);
    }

    [Fact]
    public async Task CreateInvoiceAsync_WithSalesOrderId_ShouldThrowAndNotCreate()
    {
        // FON-03: doğrudan faturaya salesOrderId verilerek siparişten-fatura kuralları atlanıyordu.
        _customerRepo.Setup(r => r.ExistsAsync(1)).ReturnsAsync(true);

        var dto = new CreateInvoiceDto
        {
            CustomerId = 1,
            WarehouseId = 1,
            SalesOrderId = 60,
            Items = { new CreateInvoiceItemDto { ProductId = 1, Quantity = 1, UnitPrice = 1m, VatRate = 20 } }
        };

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateService().CreateInvoiceAsync(dto, userId: 1));
        Assert.Contains("siparişten fatura", ex.Message);
        _invoiceRepo.Verify(r => r.AddAsync(It.IsAny<Invoice>()), Times.Never);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task IssueInvoiceAsync_AlreadyIssued_ShouldThrow()
    {
        var invoice = CreateIssuedInvoice(7, warehouseId: 1, (10, 5));
        _invoiceRepo.Setup(r => r.GetByIdWithItemsAsync(7)).ReturnsAsync(invoice);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateService().IssueInvoiceAsync(7));
    }

    // ==================== CreateInvoiceFromOrder (durum makinesi: sipariş Confirmed kalmalı) ====================

    private static SalesOrder CreateConfirmedOrder(int id, int warehouseId, Product product, int qty)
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
        order.Items.Add(new SalesOrderItem
        {
            ProductId = product.Id,
            ProductName = product.Name,
            ProductCode = $"P-{product.Id:D3}",
            Quantity = qty,
            UnitPrice = 50,
            Product = product
        });
        order.Confirm();
        return order;
    }

    [Fact]
    public async Task CreateInvoiceFromOrderAsync_ConfirmedOrder_ShouldCreateDraftAndLeaveOrderConfirmed()
    {
        // Arrange — Confirmed sipariş + rezerve stok
        const int warehouseId = 1;
        var product = CreateProductWithStock(10, warehouseId, 100);
        product.ReserveStock(warehouseId, 20, "Sipariş onayı");
        var order = CreateConfirmedOrder(50, warehouseId, product, 20);

        _orderRepo.Setup(r => r.GetByIdWithItemsAsync(50)).ReturnsAsync(order);
        _invoiceRepo.Setup(r => r.HasActiveInvoiceForOrderAsync(50)).ReturnsAsync(false);
        _invoiceRepo.Setup(r => r.GenerateInvoiceNumberAsync()).ReturnsAsync("FTR-2026-00001");
        Invoice? created = null;
        _invoiceRepo.Setup(r => r.AddAsync(It.IsAny<Invoice>()))
            .Callback<Invoice>(i => { i.Id = 500; created = i; })
            .ReturnsAsync((Invoice i) => i);
        _invoiceRepo.Setup(r => r.GetByIdWithItemsAsync(500)).ReturnsAsync(() => created);
        _mapper.Setup(m => m.Map<InvoiceDto>(It.IsAny<Invoice>())).Returns(new InvoiceDto());

        var dto = new CreateInvoiceFromOrderDto { SalesOrderId = 50, WarehouseId = warehouseId };

        // Act
        await CreateService().CreateInvoiceFromOrderAsync(dto, userId: 1);

        // Assert — fatura Draft; sipariş Invoiced'a GEÇMEZ (yalnızca Issue'da geçer); rezervasyon dokunulmaz
        Assert.NotNull(created);
        Assert.Equal(InvoiceStatus.Draft, created!.Status);
        Assert.Equal(OrderStatus.Confirmed, order.Status);
        Assert.Equal(20, product.StockLevels.First().ReservedQuantity);
        Assert.Equal(100, product.StockLevels.First().Quantity);
        _orderRepo.Verify(r => r.UpdateAsync(It.IsAny<SalesOrder>()), Times.Never);
    }

    [Fact]
    public async Task CreateInvoiceFromOrderAsync_NonConfirmedOrder_ShouldThrow()
    {
        var order = new SalesOrder
        {
            Id = 51,
            OrderNumber = "ORD-00051",
            CustomerId = 1,
            WarehouseId = 1,
            Status = OrderStatus.Draft
        };
        _orderRepo.Setup(r => r.GetByIdWithItemsAsync(51)).ReturnsAsync(order);

        var dto = new CreateInvoiceFromOrderDto { SalesOrderId = 51, WarehouseId = 1 };

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateService().CreateInvoiceFromOrderAsync(dto, userId: 1));
    }

    [Fact]
    public async Task CreateInvoiceFromOrderAsync_AlreadyHasActiveInvoice_ShouldThrow()
    {
        // Arrange — aktif fatura zaten var; ikinci from-order reddedilmeli (MarkAsInvoiced kaldırıldı,
        // bu kontrol "tek aktif fatura" garantisini sağlar).
        const int warehouseId = 1;
        var product = CreateProductWithStock(10, warehouseId, 100);
        var order = CreateConfirmedOrder(52, warehouseId, product, 10);

        _orderRepo.Setup(r => r.GetByIdWithItemsAsync(52)).ReturnsAsync(order);
        _invoiceRepo.Setup(r => r.HasActiveInvoiceForOrderAsync(52)).ReturnsAsync(true);

        var dto = new CreateInvoiceFromOrderDto { SalesOrderId = 52, WarehouseId = warehouseId };

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateService().CreateInvoiceFromOrderAsync(dto, userId: 1));

        _invoiceRepo.Verify(r => r.AddAsync(It.IsAny<Invoice>()), Times.Never);
    }

    [Fact]
    public async Task CreateInvoiceFromOrderAsync_WarehouseOverrideMismatch_ShouldThrow()
    {
        // Arrange — fatura deposu sipariş deposundan farklı → reddedilmeli (rezervasyon transfer guard'ı)
        const int orderWarehouse = 1;
        var product = CreateProductWithStock(10, orderWarehouse, 100);
        var order = CreateConfirmedOrder(53, orderWarehouse, product, 10);

        _orderRepo.Setup(r => r.GetByIdWithItemsAsync(53)).ReturnsAsync(order);
        _invoiceRepo.Setup(r => r.HasActiveInvoiceForOrderAsync(53)).ReturnsAsync(false);

        var dto = new CreateInvoiceFromOrderDto { SalesOrderId = 53, WarehouseId = 2 };

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateService().CreateInvoiceFromOrderAsync(dto, userId: 1));

        _invoiceRepo.Verify(r => r.AddAsync(It.IsAny<Invoice>()), Times.Never);
    }

    // ==================== Issue + sipariş bağlantısı (MarkAsInvoiced yalnızca Issue'da) ====================

    [Fact]
    public async Task IssueInvoiceAsync_OrderLinkedInvoice_ShouldMarkOrderInvoicedAndConsumeReservation()
    {
        // Arrange — Confirmed sipariş + rezerve stok; sipariş bağlı Draft fatura
        const int warehouseId = 1;
        const int productId = 10;
        var product = CreateProductWithStock(productId, warehouseId, 100);
        product.ReserveStock(warehouseId, 25, "Sipariş onayı");
        var order = CreateConfirmedOrder(60, warehouseId, product, 25);

        var invoice = new Invoice
        {
            Id = 8,
            InvoiceNumber = "FTR-2026-00008",
            CustomerId = 1,
            SalesOrderId = 60,
            WarehouseId = warehouseId,
            CreatedByUserId = 1,
            Status = InvoiceStatus.Draft
        };
        invoice.Items.Add(new InvoiceItem
        {
            ProductId = productId, ProductName = "Product 10", ProductCode = "P-010",
            Quantity = 25, UnitPrice = 50, Product = product
        });

        _invoiceRepo.Setup(r => r.GetByIdWithItemsAsync(8)).ReturnsAsync(invoice);
        _orderRepo.Setup(r => r.GetByIdWithItemsAsync(60)).ReturnsAsync(order);

        // Act
        await CreateService().IssueInvoiceAsync(8);

        // Assert — fatura kesildi, sipariş Invoiced'a geçti, rezervasyon tüketildi
        Assert.Equal(InvoiceStatus.Issued, invoice.Status);
        Assert.Equal(OrderStatus.Invoiced, order.Status);
        var sl = product.StockLevels.First();
        Assert.Equal(75, sl.Quantity);
        Assert.Equal(0, sl.ReservedQuantity);
        _orderRepo.Verify(r => r.UpdateAsync(order), Times.Once);
    }

    // ==================== Cancel + sipariş revert + re-reserve ====================

    [Fact]
    public async Task CancelInvoiceAsync_OrderLinkedInvoice_ShouldRevertOrderToConfirmedAndReReserve()
    {
        // Arrange — Issue sonrası durumu simüle et: stok düşülmüş, rezervasyon tüketilmiş, sipariş Invoiced.
        const int warehouseId = 1;
        const int productId = 10;
        const int qty = 25;
        var product = CreateProductWithStock(productId, warehouseId, 100);
        product.ReserveStock(warehouseId, qty, "Sipariş onayı");
        // Fatura kesimi: rezervasyonu tüket (Quantity 100→75, Reserved 25→0)
        product.IssueStock(warehouseId, qty, "Fatura kesimi", consumeReservation: true);
        Assert.Equal(75, product.StockLevels.First().Quantity);
        Assert.Equal(0, product.StockLevels.First().ReservedQuantity);

        var order = CreateConfirmedOrder(61, warehouseId, product, qty);
        order.MarkAsInvoiced();

        var invoice = new Invoice
        {
            Id = 9,
            InvoiceNumber = "FTR-2026-00009",
            CustomerId = 1,
            SalesOrderId = 61,
            WarehouseId = warehouseId,
            CreatedByUserId = 1,
            Status = InvoiceStatus.Draft
        };
        invoice.Items.Add(new InvoiceItem
        {
            ProductId = productId, ProductName = "Product 10", ProductCode = "P-010",
            Quantity = qty, UnitPrice = 50, Product = product
        });
        invoice.Issue();

        _invoiceRepo.Setup(r => r.GetByIdWithItemsAsync(9)).ReturnsAsync(invoice);
        _orderRepo.Setup(r => r.GetByIdWithItemsAsync(61)).ReturnsAsync(order);

        // Act
        await CreateService().CancelInvoiceAsync(9);

        // Assert — fatura iptal; sipariş Confirmed'e döndü; stok iade + rezervasyon yeniden kuruldu
        Assert.Equal(InvoiceStatus.Cancelled, invoice.Status);
        Assert.Equal(OrderStatus.Confirmed, order.Status);
        var sl = product.StockLevels.First();
        Assert.Equal(100, sl.Quantity);          // ReceiveStock ile iade
        Assert.Equal(qty, sl.ReservedQuantity);  // re-reserve ile rezervasyon geri
        Assert.Equal(100 - qty, sl.AvailableQuantity);
        _orderRepo.Verify(r => r.UpdateAsync(order), Times.Once);
        _stockMovementRepo.Verify(r => r.AddAsync(It.Is<StockMovement>(
            m => m.MovementType == MovementType.Return && m.Quantity == qty)), Times.Once);
    }

    [Fact]
    public async Task CancelInvoiceAsync_StandaloneInvoice_ShouldNotTouchOrderRepo()
    {
        // Arrange — SalesOrderId yok (standalone). Sipariş repository hiç çağrılmamalı.
        const int warehouseId = 1;
        const int productId = 10;
        var product = CreateProductWithStock(productId, warehouseId, 100);
        product.IssueStock(warehouseId, 10, "Standalone fatura", consumeReservation: false);

        var invoice = CreateIssuedInvoice(70, warehouseId, (productId, 10));
        invoice.Items.First(i => i.ProductId == productId).Product = product;

        _invoiceRepo.Setup(r => r.GetByIdWithItemsAsync(70)).ReturnsAsync(invoice);

        // Act
        await CreateService().CancelInvoiceAsync(70);

        // Assert
        Assert.Equal(InvoiceStatus.Cancelled, invoice.Status);
        Assert.Equal(100, product.StockLevels.First().Quantity);
        _orderRepo.Verify(r => r.GetByIdWithItemsAsync(It.IsAny<int>()), Times.Never);
        _orderRepo.Verify(r => r.UpdateAsync(It.IsAny<SalesOrder>()), Times.Never);
    }

    // ==================== Issue + standalone (rezervasyona dokunmaz) ====================

    [Fact]
    public async Task IssueInvoiceAsync_StandaloneInvoice_ShouldNotConsumeOtherReservation()
    {
        // Arrange — aynı ürün/depoda BAŞKA siparişin 30 rezervasyonu var; standalone fatura
        // yalnızca kullanılabilir stoktan (70) düşmeli, rezervasyonu yememeli.
        const int warehouseId = 1;
        const int productId = 10;
        var product = CreateProductWithStock(productId, warehouseId, 100);
        product.ReserveStock(warehouseId, 30, "Başka siparişin rezervasyonu");

        var invoice = new Invoice
        {
            Id = 71,
            InvoiceNumber = "FTR-2026-00071",
            CustomerId = 1,
            SalesOrderId = null, // standalone
            WarehouseId = warehouseId,
            CreatedByUserId = 1,
            Status = InvoiceStatus.Draft
        };
        invoice.Items.Add(new InvoiceItem
        {
            ProductId = productId, ProductName = "Product 10", ProductCode = "P-010",
            Quantity = 40, UnitPrice = 50, Product = product
        });

        _invoiceRepo.Setup(r => r.GetByIdWithItemsAsync(71)).ReturnsAsync(invoice);

        // Act
        await CreateService().IssueInvoiceAsync(71);

        // Assert — rezervasyon korunur (başka müşterinin malı yenmez)
        var sl = product.StockLevels.First();
        Assert.Equal(60, sl.Quantity);          // 100 - 40
        Assert.Equal(30, sl.ReservedQuantity);  // dokunulmadı
        Assert.Equal(30, sl.AvailableQuantity);
    }

    // ==================== DeleteInvoice (Draft silme yolu) ====================

    [Fact]
    public async Task DeleteInvoiceAsync_DraftInvoice_ShouldDeleteWithoutTouchingStock()
    {
        // Arrange — Draft fatura (Issue çağrılmamış, stok hareketi yok)
        var invoice = new Invoice
        {
            Id = 80,
            InvoiceNumber = "FTR-2026-00080",
            CustomerId = 1,
            WarehouseId = 1,
            Status = InvoiceStatus.Draft
        };
        invoice.Items.Add(new InvoiceItem { ProductId = 10, Quantity = 5, UnitPrice = 50 });

        _invoiceRepo.Setup(r => r.GetByIdWithItemsAsync(80)).ReturnsAsync(invoice);

        // Act
        await CreateService().DeleteInvoiceAsync(80);

        // Assert — silindi; stok/rezervasyon hareketi yok
        _invoiceRepo.Verify(r => r.Delete(invoice), Times.Once);
        _stockMovementRepo.Verify(r => r.AddAsync(It.IsAny<StockMovement>()), Times.Never);
        _productRepo.Verify(r => r.UpdateAsync(It.IsAny<Product>()), Times.Never);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DeleteInvoiceAsync_IssuedInvoice_ShouldThrowAndNotDelete()
    {
        var invoice = CreateIssuedInvoice(81, warehouseId: 1, (10, 5));
        _invoiceRepo.Setup(r => r.GetByIdWithItemsAsync(81)).ReturnsAsync(invoice);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateService().DeleteInvoiceAsync(81));

        _invoiceRepo.Verify(r => r.Delete(It.IsAny<Invoice>()), Times.Never);
    }

    [Fact]
    public async Task DeleteInvoiceAsync_InvoiceNotFound_ShouldThrow()
    {
        _invoiceRepo.Setup(r => r.GetByIdWithItemsAsync(404)).ReturnsAsync((Invoice?)null);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateService().DeleteInvoiceAsync(404));
    }
}
